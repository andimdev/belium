shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx, skip_vertex_transform;

/* The terrain depends on this shader to function. Don't change most things in vertex() or 
 * terrain normal calculations in fragment(). You probably only want to customize the 
 * material calculation and PBR application in fragment().
 *
 * Uniforms that begin with _ are private and will not display in the inspector. However, 
 * you can set them via code. You are welcome to create more of your own hidden uniforms.
 *
 * This system only supports albedo, height, normal, roughness. Most textures don't need the other
 * PBR channels. Height can be used as an approximation for AO. For the rare textures do need
 * additional channels, you can add maps for that one texture. e.g. an emissive map for lava.
 *
 */

// Defined Constants
#define COLOR_MAP_DEF vec4(1.0, 1.0, 1.0, 0.5)
#define DIV_255 0.003921568627450 // 1. / 255.
#define DIV_1024 0.0009765625 // 1. / 1024.
#define TAU_16TH -0.392699081698724 // -TAU / 16.

// Inline Functions
#define DECODE_BLEND(control) float(control >>14u & 0xFFu) * DIV_255
#define DECODE_AUTO(control) bool(control & 0x1u)
#define DECODE_BASE(control) int(control >>27u & 0x1Fu)
#define DECODE_OVER(control) int(control >>22u & 0x1Fu)
#define DECODE_ANGLE(control) float(control >>10u & 0xFu) * TAU_16TH
// This math recreates the scale value directly rather than using an 8 float const array.
#define DECODE_SCALE(control) (0.9 - float(((control >>7u & 0x7u) + 3u) % 8u + 1u) * 0.1)
#define DECODE_HOLE(control) bool(control >>2u & 0x1u)

#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    #define fma(a, b, c) ((a) * (b) + (c))
    #define dFdxCoarse(a) dFdx(a)
    #define dFdyCoarse(a) dFdy(a)
#endif

// Private uniforms
group_uniforms private;
uniform vec3 _target_pos = vec3(0.f);
uniform float _mesh_size = 48.f;
uniform float _subdiv = 1.f;
uniform float _tessellation_level = 0.f;
uniform uint _background_mode = 1u; // NONE = 0, FLAT = 1, NOISE = 2
uniform uint _mouse_layer = 0x80000000u; // Layer 32
uniform float _vertex_spacing = 1.0;
uniform float _vertex_density = 1.0; // = 1./_vertex_spacing
uniform float _region_size = 1024.0;
uniform float _region_texel_size = 0.0009765625; // = 1./region_size
uniform int _region_map_size = 32;
uniform int _region_map[1024];
uniform vec2 _region_locations[1024];
#define MAX_REGIONS 1024

uniform float _texture_normal_depth_array[32];
uniform float _texture_ao_strength_array[32];
uniform float _texture_ao_affect_array[32];
uniform float _texture_roughness_mod_array[32];
uniform float _texture_uv_scale_array[32];
uniform vec2 _texture_detile_array[32];
uniform vec4 _texture_color_array[32];
uniform highp sampler2DArray _height_maps : repeat_disable;
uniform highp sampler2DArray _control_maps : repeat_disable;
#define FILTER_LINEAR
#define FILTER_METHOD filter_linear_mipmap_anisotropic

uniform highp sampler2DArray _color_maps : source_color, FILTER_METHOD, repeat_disable;
uniform highp sampler2DArray _texture_array_albedo : source_color, FILTER_METHOD, repeat_enable;
uniform highp sampler2DArray _texture_array_normal : hint_normal, FILTER_METHOD, repeat_enable;
uniform vec3 _light_direction = vec3(0., 0., 0);
uniform vec3 _light_color : source_color = vec3(1.0, 1.0, .735);
group_uniforms;

// Public uniforms
group_uniforms general_uniforms;
uniform float ground_level : hint_range(-1000., 1000.) = 0.0;
uniform float region_blend : hint_range(.001, 1., 0.001) = 0.25;

uniform bool flat_terrain_normals = false;
uniform float distant_normal_scale : hint_range(1.0, 10.0, 0.1) = 2.0;
uniform float blend_sharpness : hint_range(0, 1) = 0.5;
group_uniforms;


group_uniforms mipmaps;
uniform float bias_distance : hint_range(0.0, 16384.0, 0.1) = 512.0;
uniform float mipmap_bias : hint_range(0.5, 1.5, 0.01) = 1.0;
uniform float depth_blur : hint_range(0.0, 35.0, 0.1) = 0.0;
group_uniforms;



// ---------------------------------------------------------------------------
// Caminos de tierra de Belium
// Se pinta con las texturas de camino (path_texture_a / path_texture_extra, el id
// que muestran en la lista de Terrain3D) y el borde sale solo: hojas de hierba,
// labio oscuro y sombra suave sobre la tierra. Distancias en metros.
// El resto del archivo es el shader que genera Terrain3D 1.1.0: si se actualiza
// el addon, hay que volver a generarlo (Docs/terrain_paths.md).
// ---------------------------------------------------------------------------
group_uniforms path;
uniform int path_texture_a : hint_range(0, 31) = 2;
// Segunda textura de camino; -1 = ninguna.
uniform int path_texture_extra : hint_range(-1, 31) = -1;
uniform int path_ground_id : hint_range(0, 31) = 0;
uniform vec3 path_tint : source_color = vec3(1.0);
uniform float path_expand : hint_range(-0.4, 0.5, 0.01) = 0.0;
uniform float path_corner_radius : hint_range(0.0, 0.5, 0.01) = 0.12;
uniform float path_tooth_size : hint_range(0.05, 0.5, 0.01) = 0.2;
uniform float path_tooth_length : hint_range(0.0, 0.3, 0.005) = 0.09;
uniform float path_lip_length : hint_range(0.0, 0.2, 0.005) = 0.045;
uniform vec3 path_lip_color : source_color = vec3(0.72, 0.76, 0.62);
uniform float path_shade_width : hint_range(0.05, 0.9, 0.01) = 0.55;
uniform vec3 path_shade_color : source_color = vec3(0.66, 0.52, 0.42);
uniform float path_variation : hint_range(0.0, 0.3, 0.01) = 0.07;
group_uniforms;

// Desniveles: la cara de tierra de un escalón del terreno. Solo sale en los
// escalones marcados con la herramienta de navegación de Terrain3D (basta marcar
// los vértices de abajo o los de arriba). La marca no depende de la textura
// pintada: se queda aunque se borre. Distancias en metros.
group_uniforms ledge;
uniform bool ledge_enabled = true;
uniform float ledge_min_height : hint_range(0.1, 2.0, 0.05) = 0.25;
uniform float ledge_max_height : hint_range(0.2, 6.0, 0.05) = 1.5;
uniform vec3 ledge_light_color : source_color = vec3(0.66, 0.36, 0.08);
uniform vec3 ledge_dark_color : source_color = vec3(0.36, 0.135, 0.035);
uniform vec3 ledge_shadow_color : source_color = vec3(0.31, 0.11, 0.03);
uniform vec3 ledge_fringe_color : source_color = vec3(0.58, 0.52, 0.30);
// Franjas claras cada 2 metros.
uniform int ledge_columns : hint_range(1, 8) = 3;
uniform float ledge_irregularity : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float ledge_top : hint_range(0.0, 0.6, 0.01) = 0.2;
uniform float ledge_bottom : hint_range(0.4, 1.0, 0.01) = 0.86;
uniform float ledge_end_radius : hint_range(0.05, 1.0, 0.01) = 0.6;
uniform float ledge_shadow_width : hint_range(0.0, 0.6, 0.01) = 0.17;
uniform float ledge_fringe_width : hint_range(0.0, 0.4, 0.01) = 0.16;
uniform float ledge_tooth_size : hint_range(0.05, 0.5, 0.01) = 0.16;
uniform float ledge_tooth_length : hint_range(0.0, 0.3, 0.005) = 0.09;
group_uniforms;

// Varyings & Types

struct material {
	vec4 albedo_height;
	vec4 normal_rough;
	float normal_map_depth;
	float ao;
	float ao_affect;
	float total_weight;
};

varying vec3 v_vertex;
varying float v_vertex_xz_dist;
varying vec3 v_camera_pos;

////////////////////////
// Vertex
////////////////////////

// Takes in world space XZ (UV) coordinates
// Returns ivec3 with:
// XY: (0 to _region_size - 1) coordinates within a region
// Z: layer index used for texturearrays, -1 if not in a region
ivec3 get_index_coord(const vec2 uv) {
	vec2 r_uv = round(uv);
	ivec2 pos = ivec2(floor(r_uv * _region_texel_size)) + (_region_map_size / 2);
	int bounds = int(uint(pos.x | pos.y) < uint(_region_map_size));
	int map_val = _region_map[pos.y * _region_map_size + pos.x];
	int raw_index = map_val - 1;
	// Real regions limited by max_regions
	int is_region = bounds * int(raw_index >= 0) * int(raw_index < MAX_REGIONS);
	// Editor dummies are negative; keep them != -1 so the shader still sees a region
	int is_dummy = bounds * int(map_val < 0);
	int layer_index = is_region * raw_index
	               + is_dummy * (map_val - 1)
	               - (1 - is_region - is_dummy);
	return ivec3(ivec2(mod(r_uv, _region_size)), layer_index);
}

// Takes in descaled (world_space / region_size) world to region space XZ (UV2) coordinates, returns vec3 with:
// XY: (0. to 1.) coordinates within a region
// Z: layer index used for texturearrays, -1 if not in a region
vec3 get_index_uv(const vec2 uv2) {
	ivec2 pos = ivec2(floor(uv2)) + (_region_map_size / 2);
	int bounds = int(uint(pos.x | pos.y) < uint(_region_map_size));
	int map_val = _region_map[pos.y * _region_map_size + pos.x];
	int raw_index = map_val - 1;
	int is_region = bounds * int(raw_index >= 0) * int(raw_index < MAX_REGIONS);
	int is_dummy = bounds * int(map_val < 0);
	int layer_index = is_region * raw_index
	               + is_dummy * (map_val - 1)
	               - (1 - is_region - is_dummy);
	return vec3(uv2 - _region_locations[layer_index], float(layer_index));
}

float interpolated_height(vec2 pos) {
	const vec2 offsets = vec2(0, 1);
	vec2 index_id = floor(pos);
	ivec3 index[4];
	index[0] = get_index_coord(index_id + offsets.xy);
	index[1] = get_index_coord(index_id + offsets.yy);
	index[2] = get_index_coord(index_id + offsets.yx);
	index[3] = get_index_coord(index_id + offsets.xx);
	float h0 = texelFetch(_height_maps, index[0], 0).r;
	float h1 = texelFetch(_height_maps, index[1], 0).r;
	float h2 = texelFetch(_height_maps, index[2], 0).r;
	float h3 = texelFetch(_height_maps, index[3], 0).r;
	vec2 f = fract(pos);
	vec2 i = 1.0 - f;
	vec4 w = vec4(i.x * f.y, f.x * f.y, f.x * i.y, i.x * i.y);
	float h = h0 * w[0] + h1 * w[1] + h2 * w[2] + h3 * w[3];
	return h;
}

// Takes in UV2 region space coordinates, returns 1.0 or 0.0 if a region is present or not.
float check_region(const vec2 uv2) {
	ivec2 pos = ivec2(floor(uv2)) + (_region_map_size / 2);
    int bounds = int(uint(pos.x | pos.y) < uint(_region_map_size));
    int raw_index = _region_map[pos.y * _region_map_size + pos.x] - 1;
    int is_valid = bounds * int(raw_index >= 0) * int(raw_index < MAX_REGIONS);
	return float(is_valid);
}

// Takes in UV2 region space coordinates, returns a blend value (0 - 1 range) between empty, and valid regions
float get_region_blend(vec2 uv2) {
	uv2 -= 0.5011; // correct for floating point error
	const vec2 offset = vec2(0.0, 1.0);
	float a = check_region(uv2 + offset.xy);
	float b = check_region(uv2 + offset.yy);
	float c = check_region(uv2 + offset.yx);
	float d = check_region(uv2 + offset.xx);
	vec2 blend_factor = vec2(2.0 + 126.0 * (1.0 - region_blend));
	vec2 f = clamp(fract(uv2), 1e-6, 1.0 - 1e-6);
	vec2 w = 1.0 / (1.0 + exp(blend_factor * log((1.0 - f) / f)));
	float blend = mix(mix(d, c, w.x), mix(a, b, w.x), w.y);
	return (1.0 - blend) * 2.0;
}


void vertex() {
	// Save Camera Position to varying for access in later functions
	v_camera_pos = MAIN_CAM_INV_VIEW_MATRIX[3].xyz;

	// Get vertex of flat plane in world coordinates and set world UV
	v_vertex = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;

	// Distance from target node to vertex on a flat plane
	v_vertex_xz_dist = length(v_vertex.xz - _target_pos.xz);

	// Geomorph vertex across clipmap LODs, set end and start for linear height interpolate
	float scale = MODEL_MATRIX[0][0];
	float inv_scale = 1.0 / scale;
	float max_xz = max(abs(v_vertex.x - _target_pos.x), abs(v_vertex.z - _target_pos.z));
	float vertex_lerp = smoothstep(0.0, 1.0, (max_xz * inv_scale - _mesh_size - 4.0) / (_mesh_size - 4.0));
	vec2 vertex_fract = fract(VERTEX.xz * 0.5) * 2.0;
	// For LOD0 morph from a regular grid to an alternating grid to align with LOD1+
	vec2 shift = (scale < _vertex_spacing / _subdiv + 1e-6) ? // LOD0 or not
		// Shift from regular to symmetric
		mix(vertex_fract, vec2(vertex_fract.x, -vertex_fract.y),
			round(fract(round(mod(v_vertex.z * inv_scale, 4.0)) *
			round(mod(v_vertex.x * inv_scale, 4.0)) * 0.25))) :
		// Symmetric shift
		vertex_fract * round((fract(v_vertex.xz * 0.25 * inv_scale) - 0.5) * 4.0);
	vec2 start_pos = v_vertex.xz * _vertex_density;
	vec2 end_pos = (v_vertex.xz - shift * scale) * _vertex_density;
	v_vertex.xz -= shift * scale * vertex_lerp;

	// UV coordinates in region space. 0-1 covers 1 region, 1-2 is the next region, etc.
	UV = v_vertex.xz * _vertex_density;

	// UV coordinates in region space + texel offset. Values are 0 to 1 within regions
	UV2 = fma(UV, vec2(_region_texel_size), vec2(0.5 * _region_texel_size));

	// Discard vertices for Holes. 1 lookup
	ivec3 v_region = get_index_coord(start_pos);
	uint control = floatBitsToUint(texelFetch(_control_maps, v_region, 0)).r;
	bool hole = DECODE_HOLE(control);

	vec3 displacement = vec3(0.);
	// Show holes to all cameras except mouse camera (on exactly 1 layer)
	if ( !(CAMERA_VISIBLE_LAYERS == _mouse_layer) && (hole
		)){
		v_vertex.x = 0. / 0.;
	} else {
		// Set final vertex height.
		float h;
		// This branch is static for each of the clipmap segments
		// Interpolated reads only occur where sub-texel values are required.
		if (scale < _vertex_spacing) {
			h = interpolated_height(UV);
		} else {
			ivec3 coord_a = get_index_coord(start_pos);
			ivec3 coord_b = get_index_coord(end_pos);
			h = mix(texelFetch(_height_maps, coord_a, 0).r, texelFetch(_height_maps, coord_b, 0).r, vertex_lerp);
		}

		// Apply background ground level and region blend, dont include texel offset
		h = mix(h, ground_level, smoothstep(0.0, 1.0, get_region_blend(UV * _region_texel_size)));

		v_vertex.y = h;
	}

	// Convert model space to view space w/ skip_vertex_transform render mode
	// Include displacement without modifying v_vertex.
	VERTEX = (VIEW_MATRIX * vec4(v_vertex + displacement, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	BINORMAL = normalize((MODELVIEW_MATRIX * vec4(BINORMAL, 0.0)).xyz);
	TANGENT = normalize((MODELVIEW_MATRIX * vec4(TANGENT, 0.0)).xyz);
}

////////////////////////
// Fragment
////////////////////////

float random(in vec2 xy) {
	return fract(sin(dot(xy, vec2(12.9898, 78.233))) * 43758.5453);
}

vec2 rotate_vec2(const vec2 v, const vec2 cs) {
	return vec2(fma(cs.x, v.x,  cs.y * v.y), fma(cs.x, v.y, -cs.y * v.x));
}

// 2-4 lookups ( 2-6 with dual scaling )
void accumulate_material(vec3 base_ddx, vec3 base_ddy, const mat3 TNB, const float weight, const ivec3 index,
			const uint control, const vec2 texture_weight, const ivec2 texture_id, const vec3 i_normal,
			float h, inout material mat) {

	// Applying scaling before projection reduces the number of multiplys ops required.
	vec3 i_vertex = v_vertex;

	// Control map scale
	float control_scale = DECODE_SCALE(control);
	base_ddx *= control_scale;
	base_ddy *= control_scale;
	i_vertex *= control_scale;
	h *= control_scale;

	// Index position for detiling.
	vec2 i_pos = fma(_region_locations[index.z], vec2(_region_size), vec2(index.xy));
	i_pos *= _vertex_spacing * control_scale;

	// Projection
	vec2 i_uv = i_vertex.xz;
	vec4 i_dd = vec4(base_ddx.xz, base_ddy.xz);
	mat2 p_align = mat2(1.);

	// Control map rotation. Must be applied seperatley from detiling to maintain UV continuity.
	float c_angle = DECODE_ANGLE(control);
	vec2 c_cs_angle = vec2(cos(c_angle), sin(c_angle));
	i_uv = rotate_vec2(i_uv, c_cs_angle);
	i_pos = rotate_vec2(i_pos, c_cs_angle);

	// Blend adjustment of Higher ID from Lower ID normal map in world space.
	float world_normal = 1.;
	// mat3 multiply, reduced to 2x fma and 1x mult.
	#define FAST_WORLD_NORMAL(n) fma(TNB[0], vec3(n.x), fma(TNB[2], vec3(n.z), TNB[1] * vec3(n.y)))
	
	float blend = DECODE_BLEND(control); // only used for branching.
	float sharpness = fma(60., blend_sharpness, 4.);


	// 1st Texture Asset ID
	if (blend < 1.0 
			) {
		int id = texture_id[0];
		float id_w = texture_weight[0];
		float id_scale = _texture_uv_scale_array[id];
		vec4 id_dd = i_dd * id_scale;

		// Detiling and Control map rotation
		vec2 uv_center = floor(fma(i_pos, vec2(id_scale), vec2(0.5)));
		vec2 id_detile = fma(random(uv_center), 2.0, -1.0) * _texture_detile_array[id] * TAU;
		vec2 id_cs_angle = vec2(cos(id_detile.x), sin(id_detile.x));
		// Apply UV rotation and shift around pivot.
		vec2 id_uv = rotate_vec2(fma(i_uv, vec2(id_scale), -uv_center), id_cs_angle) + uv_center + id_detile.y - 0.5;
		// Manual transpose to rotate derivatives and normals counter to uv rotation whilst also
		// including control map rotation. avoids extra matrix op, and sin/cos calls.
		id_cs_angle = vec2(
			fma(id_cs_angle.x, c_cs_angle.x, -id_cs_angle.y * c_cs_angle.y),
			fma(id_cs_angle.y, c_cs_angle.x, id_cs_angle.x * c_cs_angle.y));
		// Align derivatives for correct anisotropic filtering
		id_dd.xy = rotate_vec2(id_dd.xy, id_cs_angle);
		id_dd.zw = rotate_vec2(id_dd.zw, id_cs_angle);

		vec4 alb = textureGrad(_texture_array_albedo, vec3(id_uv, float(id)), id_dd.xy, id_dd.zw);
		vec4 nrm = textureGrad(_texture_array_normal, vec3(id_uv, float(id)), id_dd.xy, id_dd.zw);
		alb.rgb *= _texture_color_array[id].rgb;
		nrm.a = clamp(nrm.a + _texture_roughness_mod_array[id], 0., 1.);
		// Unpack and rotate normal map.
		nrm.xyz = fma(nrm.xzy, vec3(2.0), vec3(-1.0));
		float ao = length(nrm.xyz) * 2.0 - 1.0;
		ao = mix(ao * ao * _texture_ao_strength_array[id] + 1.0 - _texture_ao_strength_array[id], 1.0, alb.a * alb.a);
		nrm.xyz = normalize(nrm.xyz);
		nrm.xz = rotate_vec2(nrm.xz, id_cs_angle) * p_align;

		world_normal = FAST_WORLD_NORMAL(nrm).y;

		float id_weight = exp2(sharpness * log2(weight + id_w + alb.a)) * weight;
		mat.albedo_height = fma(alb, vec4(id_weight), mat.albedo_height);
		mat.normal_rough = fma(nrm, vec4(id_weight), mat.normal_rough);
		mat.normal_map_depth = fma(_texture_normal_depth_array[id], id_weight, mat.normal_map_depth);
		mat.ao = fma(ao, id_weight, mat.ao);
		mat.ao_affect = fma(_texture_ao_affect_array[id], id_weight, mat.ao_affect);
		mat.total_weight += id_weight;
	}

	// 2nd Texture Asset ID
	if (blend > 0.0 && texture_id[1] != texture_id[0]
		) {
		int id = texture_id[1];
		float id_w = texture_weight[1];
		float id_scale = _texture_uv_scale_array[id];
		vec4 id_dd = i_dd * id_scale;

		// Detiling and Control map rotation
		vec2 uv_center = floor(fma(i_pos, vec2(id_scale), vec2(0.5)));
		vec2 id_detile = fma(random(uv_center), 2.0, -1.0) * _texture_detile_array[id] * TAU;
		vec2 id_cs_angle = vec2(cos(id_detile.x), sin(id_detile.x));
		// Apply UV rotation and shift around pivot.
		vec2 id_uv = rotate_vec2(fma(i_uv, vec2(id_scale), -uv_center), id_cs_angle) + uv_center + id_detile.y - 0.5;
		// Manual transpose to rotate derivatives and normals counter to uv rotation whilst also
		// including control map rotation. avoids extra matrix op, and sin/cos calls.
		id_cs_angle = vec2(
			fma(id_cs_angle.x, c_cs_angle.x, -id_cs_angle.y * c_cs_angle.y),
			fma(id_cs_angle.y, c_cs_angle.x, id_cs_angle.x * c_cs_angle.y));
		// Align derivatives for correct anisotropic filtering
		id_dd.xy = rotate_vec2(id_dd.xy, id_cs_angle);
		id_dd.zw = rotate_vec2(id_dd.zw, id_cs_angle);

		vec4 alb = textureGrad(_texture_array_albedo, vec3(id_uv, float(id)), id_dd.xy, id_dd.zw);
		vec4 nrm = textureGrad(_texture_array_normal, vec3(id_uv, float(id)), id_dd.xy, id_dd.zw);
		alb.rgb *= _texture_color_array[id].rgb;
		nrm.a = clamp(nrm.a + _texture_roughness_mod_array[id], 0., 1.);
		// Unpack and rotate normal map.
		nrm.xyz = fma(nrm.xzy, vec3(2.0), vec3(-1.0));
		float ao = length(nrm.xyz) * 2.0 - 1.0;
		ao = mix(ao * ao * _texture_ao_strength_array[id] + 1.0 - _texture_ao_strength_array[id], 1.0, alb.a * alb.a);
		nrm.xyz = normalize(nrm.xyz);
		nrm.xz = rotate_vec2(nrm.xz, id_cs_angle) * p_align;

		float id_weight = exp2(sharpness * log2(weight + id_w + alb.a * clamp(world_normal, 0., 1.))) * weight;
		mat.albedo_height = fma(alb, vec4(id_weight), mat.albedo_height);
		mat.normal_rough = fma(nrm, vec4(id_weight), mat.normal_rough);
		mat.normal_map_depth = fma(_texture_normal_depth_array[id], id_weight, mat.normal_map_depth);
		mat.ao = fma(ao, id_weight, mat.ao);
		mat.ao_affect = fma(_texture_ao_affect_array[id], id_weight, mat.ao_affect);
		mat.total_weight += id_weight;
	}
}

// Height from a provided index avoids repeating the region map lookup.
// index_id & offset are still required for the world-background blend path.
float get_height(const ivec3 index, const vec2 index_id, const vec2 offset) {
	float height = texelFetch(_height_maps, index, 0).r;
	if (_background_mode != 0u) {
		float blend = get_region_blend(index_id * _region_texel_size + offset * _region_texel_size);
		height = mix(height, ground_level, smoothstep(0., 1., blend));
	}

	return height;
}

float get_height(const vec2 index_id, const vec2 offset) {
	return get_height(get_index_coord(index_id + offset), index_id, offset);
}



float path_hash(float n) { return fract(sin(n * 127.1) * 43758.5453); }

float path_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(random(i), random(i + vec2(1, 0)), f.x),
		mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// Fila de hojas puntiagudas a lo largo del borde (0 = valle, 1 = punta).
float path_teeth(float t, float seed) {
	t = t / path_tooth_size + seed;
	// Ancho irregular: estira y encoge las hojas sin que se crucen.
	t += 0.55 * sin(t * 1.3 + seed) + 0.25 * sin(t * 2.9);
	float i = floor(t);
	float f = fract(t);
	float peak = mix(0.35, 0.65, path_hash(i + seed));
	float leaf = f < peak ? f / peak : (1.0 - f) / (1.0 - peak);
	return sqrt(leaf) * mix(0.3, 1.0, path_hash(i * 1.7 + seed + 3.1));
}

bool path_is_id(int id) {
	return id == path_texture_a || id == path_texture_extra;
}

// Textura que domina en un vértice (la base o la superpuesta con el spray).
int path_dominant_id(uint control) {
	return DECODE_BLEND(control) < 0.5 ? DECODE_BASE(control) : DECODE_OVER(control);
}

bool path_is_dirt(vec2 cell) {
	ivec3 idx = get_index_coord(cell);
	return idx.z > -1 && path_is_id(path_dominant_id(floatBitsToUint(texelFetch(_control_maps, idx, 0).r)));
}

vec3 path_albedo(int id, vec2 p, vec2 ddx, vec2 ddy) {
	float s = _texture_uv_scale_array[id];
	return textureGrad(_texture_array_albedo, vec3(p * s, float(id)), ddx * s, ddy * s).rgb * _texture_color_array[id].rgb;
}

// Distancia con signo al borde del camino (positiva dentro de la tierra) en x;
// en y, la coordenada a lo largo del borde. Cada vértice pintado es una celda.
vec2 path_distance(vec2 p) {
	vec2 c = round(p);
	bool inside = path_is_dirt(c);
	if (!inside && path_expand <= 0.0) {
		return vec2(-1.0, 0.0);
	}
	float best = 1.0;
	vec2 dir = vec2(0.0);
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 o = vec2(float(x), float(y));
			if ((x == 0 && y == 0) || path_is_dirt(c + o) == inside) {
				continue;
			}
			vec2 q = p - (c + o);
			vec2 e = max(abs(q) - (0.5 - path_corner_radius), vec2(0.0));
			float d = max(length(e) - path_corner_radius, 0.0);
			if (d < best) {
				best = d;
				dir = e * sign(q);
			}
		}
	}
	float along = abs(dir.x) > abs(dir.y) ? p.y : p.x + 37.0;
	return vec2((inside ? best : -best) * _vertex_spacing + path_expand, along * _vertex_spacing);
}

// Lados de una casilla que cruza un escalón marcado: norte, este, sur y oeste (0 o 1).
// Los vértices van en el orden (0,0), (1,0), (1,1), (0,1).
vec4 ledge_sides(vec2 cell, out vec4 height) {
	const vec2 corners[4] = vec2[4](vec2(0.0, 0.0), vec2(1.0, 0.0), vec2(1.0, 1.0), vec2(0.0, 1.0));
	vec4 marked = vec4(0.0);
	height = vec4(0.0);
	for (int i = 0; i < 4; i++) {
		ivec3 idx = get_index_coord(cell + corners[i]);
		if (idx.z < 0) {
			return vec4(0.0);
		}
		height[i] = texelFetch(_height_maps, idx, 0).r;
		marked[i] = float(floatBitsToUint(texelFetch(_control_maps, idx, 0).r) >> 1u & 1u);
	}
	vec4 rise = abs(height - height.yzwx);
	return step(ledge_min_height, rise) * step(rise, vec4(ledge_max_height)) * max(marked, marked.yzwx);
}

// El escalón sigue en esta casilla si la cruza de lado a lado.
bool ledge_crosses(vec2 cell) {
	vec4 height;
	return dot(ledge_sides(cell, height), vec4(1.0)) == 2.0;
}

float ledge_hash(vec2 p) { return fract(sin(dot(mod(p, 289.0), vec2(12.9898, 78.233))) * 43758.5453); }

// Hojas a lo largo de un tramo (s de 0 a 1). Un tramo acaba siempre en valle, así
// que las hojas de una casilla empalman con las de la siguiente.
float ledge_teeth(float s, float span, vec2 cell, float seed) {
	float n = max(round(span / ledge_tooth_size), 1.0);
	float t = s * n + 0.6 * (ledge_hash(cell + seed) - 0.5) * sin(PI * s) + 0.3 * sin(TAU * s * floor(n * 0.5));
	float i = floor(t);
	float f = fract(t);
	float peak = mix(0.35, 0.65, ledge_hash(cell + vec2(i * 7.3, seed)));
	float leaf = f < peak ? f / peak : (1.0 - f) / (1.0 - peak);
	return sqrt(leaf) * mix(0.35, 1.0, ledge_hash(cell + vec2(seed + 3.1, i * 5.7)));
}

void fragment() {
	// Recover UVs
	vec2 uv = UV;
	vec2 uv2 = UV2;
	
	// Lookup offsets, ID and blend weight
	vec3 region_uv = get_index_uv(uv2);
	const vec3 offsets = vec3(0, 1, 2);
	vec2 index_id = floor(uv);
	vec2 weight = min(fract(uv), 1.0 - 1e-7);
	vec2 invert = 1.0 - weight;
	vec4 weights = vec4(
		invert.x * weight.y, // 0
		weight.x * weight.y, // 1
		weight.x * invert.y, // 2
		invert.x * invert.y  // 3
	);

	ivec3 index[4];
	// Control map lookups
	// Fast path: when the (0,0) corner is at least two texels inside a region
	// every sample needed for this cell (offsets 0..2) shares the same
	// layer and needs only integer arithmetic; no region map lookup or mod.
	// Slow path: Borders, missing regions, editor dummies and negative coordinates
	// stay on the original slow per-lookup path.
	index[3] = get_index_coord(index_id + offsets.xx); // (0,0)
	bool idx_fast = index[3].z >= 0 && max(index[3].x, index[3].y) < int(_region_size) - 2;
	if (idx_fast) {
		index[0] = index[3] + ivec3(0, 1, 0); // (0,1)
		index[1] = index[3] + ivec3(1, 1, 0); // (1,1)
		index[2] = index[3] + ivec3(1, 0, 0); // (1,0)
	} else {
		index[0] = get_index_coord(index_id + offsets.xy);
		index[1] = get_index_coord(index_id + offsets.yy);
		index[2] = get_index_coord(index_id + offsets.yx);
	}
	
	vec3 base_ddx = dFdxCoarse(v_vertex);
	vec3 base_ddy = dFdyCoarse(v_vertex);
	// Calculate the effective mipmap for regionspace, and when less than 0,
	// skip all extra lookups required for bilinear blend.
	float region_mip = log2(max(length(base_ddx.xz), length(base_ddy.xz)) * _vertex_density);
	bool bilerp = region_mip < 4.0 && any(greaterThan(ivec4(index[0].z, index[1].z, index[2].z, index[3].z), ivec4(-1)));

	// Terrain normals
	vec3 index_normal[4];
	float h[4];
	// Allows for additional derivatives, eg world background, brush previews etc
	float u = 0.0;
	float v = 0.0;


	h[3] = get_height(index[3], index_id, offsets.xx); // (0,0)
	h[2] = get_height(index[2], index_id, offsets.yx); // (1,0)
	h[0] = get_height(index[0], index_id, offsets.xy); // (0,1)
	index_normal[3] = normalize(vec3(h[3] - h[2] + u, _vertex_spacing, h[3] - h[0] + v));

	// Set flat world normal - overwritten if bilerp is true
	vec3 w_normal = index_normal[3];

	// Adjust derivatives for mipmap bias and depth blur effect
	float bias = mix(mipmap_bias,
		depth_blur + 1.,
		smoothstep(0.0, 1.0, (v_vertex_xz_dist - bias_distance) * DIV_1024));
	base_ddx *= bias;
	base_ddy *= bias;

	// Color map
	vec4 color_map = region_uv.z > -1.0 ? textureLod(_color_maps, region_uv, region_mip) : COLOR_MAP_DEF;

	// Branching smooth normals and manually interpolated color map - fixes cross region artifacts
	if (bilerp) {
		// 4 lookups if linear filtering, else 1 lookup.
		vec4 col_map[4];
		col_map[3] = index[3].z > -1 ? texelFetch(_color_maps, index[3], 0) : COLOR_MAP_DEF;
		#ifdef FILTER_LINEAR
		col_map[0] = index[0].z > -1 ? texelFetch(_color_maps, index[0], 0) : COLOR_MAP_DEF;
		col_map[1] = index[1].z > -1 ? texelFetch(_color_maps, index[1], 0) : COLOR_MAP_DEF;
		col_map[2] = index[2].z > -1 ? texelFetch(_color_maps, index[2], 0) : COLOR_MAP_DEF;

		color_map =
			col_map[0] * weights[0] +
			col_map[1] * weights[1] +
			col_map[2] * weights[2] +
			col_map[3] * weights[3] ;
		#else
		color_map = col_map[3];
		#endif

		// 5 lookups
		// Fetch the additional required height values for smooth normals
		// Fast path: the four additional locations are simple offsets of index[3];
		// Slow path: fall back to full region lookup
		h[1] = get_height(index[1], index_id, offsets.yy); // (1,1)

		ivec3 i4, i5, i6, i7;
		if (idx_fast) {
			i4 = index[3] + ivec3(1, 2, 0); // (1,2)
			i5 = index[3] + ivec3(2, 1, 0); // (2,1)
			i6 = index[3] + ivec3(2, 0, 0); // (2,0)
			i7 = index[3] + ivec3(0, 2, 0); // (0,2)
		} else {
			i4 = get_index_coord(index_id + offsets.yz);
			i5 = get_index_coord(index_id + offsets.zy);
			i6 = get_index_coord(index_id + offsets.zx);
			i7 = get_index_coord(index_id + offsets.xz);
		}

		float h_4 = get_height(i4, index_id, offsets.yz);
		float h_5 = get_height(i5, index_id, offsets.zy);
		float h_6 = get_height(i6, index_id, offsets.zx);
		float h_7 = get_height(i7, index_id, offsets.xz);

		// Calculate the normal for the remaining index ids.
		index_normal[0] = normalize(vec3(h[0] - h[1] + u, _vertex_spacing, h[0] - h_7 + v));
		index_normal[1] = normalize(vec3(h[1] - h_5 + u, _vertex_spacing, h[1] - h_4 + v));
		index_normal[2] = normalize(vec3(h[2] - h_6 + u, _vertex_spacing, h[2] - h[1] + v));

		// Set interpolated world normal
		w_normal =
			index_normal[0] * weights[0] +
			index_normal[1] * weights[1] +
			index_normal[2] * weights[2] +
			index_normal[3] * weights[3] ;
	}

	vec3 w_tangent = normalize(cross(w_normal, vec3(0.0, 0.0, 1.0)));
	vec3 w_binormal = normalize(cross(w_normal, w_tangent));
	mat3 TNB = mat3(w_tangent, w_normal, w_binormal);

	// Apply terrain normals
	if (flat_terrain_normals) {
		NORMAL = normalize(cross(dFdyCoarse(VERTEX), dFdxCoarse(VERTEX)));
		TANGENT = normalize(cross(NORMAL, VIEW_MATRIX[2].xyz));
		BINORMAL = normalize(cross(NORMAL, TANGENT));
	} else {
		NORMAL = mat3(VIEW_MATRIX) * w_normal;
		TANGENT = mat3(VIEW_MATRIX) * w_tangent;
		BINORMAL = mat3(VIEW_MATRIX) * w_binormal;
	}

	// Get index control data
	// 1 - 4 lookups
	uvec4 control = uvec4(floatBitsToUint(texelFetch(_control_maps, index[3], 0).r));
	if (bilerp) {
		control = uvec4(
		floatBitsToUint(texelFetch(_control_maps, index[0], 0).r),
		floatBitsToUint(texelFetch(_control_maps, index[1], 0).r),
		floatBitsToUint(texelFetch(_control_maps, index[2], 0).r),
		control[3]);
	}

	// La tierra se dibuja aparte: aquí debajo queda la hierba.
	vec2 path_mix = vec2(0.0);
	for (int i = 0; i < 4; i++) {
		int id = path_dominant_id(control[i]);
		path_mix += weights[i] * vec2(float(id == path_texture_a), float(id == path_texture_extra));
		if (path_is_id(DECODE_BASE(control[i]))) {
			control[i] = (control[i] & 0x07FFFFFFu) | (uint(path_ground_id) << 27u);
		}
		if (path_is_id(DECODE_OVER(control[i]))) {
			control[i] = (control[i] & 0xF83FFFFFu) | (uint(path_ground_id) << 22u);
		}
	}


	// Texture weights
	// Vectorised Deocode of all texture IDs, then swizzle to per index mapping.
	// Passed to accumulate_material to avoid repeated decoding.
	ivec4 t_id[2] = {ivec4(control >> uvec4(27u) & uvec4(0x1Fu)),
		ivec4(control >> uvec4(22u) & uvec4(0x1Fu))};
	ivec2 texture_ids[4] = ivec2[4](
		ivec2(t_id[0].x, t_id[1].x),
		ivec2(t_id[0].y, t_id[1].y),
		ivec2(t_id[0].z, t_id[1].z),
		ivec2(t_id[0].w, t_id[1].w));

	// uninterpolated weights.
	vec4 weights_id_1 = vec4(control >> uvec4(14u) & uvec4(0xFFu)) * DIV_255;
	vec4 weights_id_0 = 1.0 - weights_id_1;
	vec2 t_weights[4] = vec2[4](
				vec2(weights_id_0[0], weights_id_1[0]),
				vec2(weights_id_0[1], weights_id_1[1]),
				vec2(weights_id_0[2], weights_id_1[2]),
				vec2(weights_id_0[3], weights_id_1[3]));
	// interpolated weights
	if (bilerp) {
		t_weights = {vec2(0), vec2(0), vec2(0), vec2(0)};
		weights_id_0 *= weights;
		weights_id_1 *= weights;
		for (int i = 0; i < 4; i++) {
			vec2 w_0 = vec2(weights_id_0[i]);
			vec2 w_1 = vec2(weights_id_1[i]);
			ivec2 id_0 = texture_ids[i].xx;
			ivec2 id_1 = texture_ids[i].yy;
			t_weights[0] += fma(w_0, vec2(equal(texture_ids[0], id_0)), w_1 * vec2(equal(texture_ids[0], id_1)));
			t_weights[1] += fma(w_0, vec2(equal(texture_ids[1], id_0)), w_1 * vec2(equal(texture_ids[1], id_1)));
			t_weights[2] += fma(w_0, vec2(equal(texture_ids[2], id_0)), w_1 * vec2(equal(texture_ids[2], id_1)));
			t_weights[3] += fma(w_0, vec2(equal(texture_ids[3], id_0)), w_1 * vec2(equal(texture_ids[3], id_1)));
		}
	}

	// Struct to accumulate all texture data.
	material mat = material(vec4(0.0), vec4(0.0), 0., 0., 0., 0.);

	// 2 - 4 lookups, 2 - 6 if dual scale texture
	accumulate_material(base_ddx, base_ddy, TNB, weights[3], index[3], control[3], t_weights[3],
		texture_ids[3], index_normal[3], h[3], mat);

	// 6 - 12 lookups, 6 - 18 if dual scale texture
	if (bilerp) {
		accumulate_material(base_ddx, base_ddy, TNB, weights[2], index[2], control[2], t_weights[2],
			texture_ids[2], index_normal[2], h[2], mat);
		accumulate_material(base_ddx, base_ddy, TNB, weights[1], index[1], control[1], t_weights[1],
			texture_ids[1], index_normal[1], h[1], mat);
		accumulate_material(base_ddx, base_ddy, TNB, weights[0], index[0], control[0], t_weights[0],
			texture_ids[0], index_normal[0], h[0], mat);
	}

	// normalize accumulated values back to 0.0 - 1.0 range.
	float weight_inv = 1.0 / max(mat.total_weight, 1e-8);
	mat.albedo_height *= weight_inv;
	mat.normal_rough *= weight_inv;
	mat.normal_map_depth *= weight_inv;
	mat.ao *= weight_inv;
	mat.ao_affect *= weight_inv;

	// Camino de tierra
	vec2 path = region_mip < 4.0 && region_uv.z > -1.0 ? path_distance(uv) : vec2(-1.0, 0.0);
	if (path.x > -0.02) {
		float px = max(length(base_ddx.xz), length(base_ddy.xz));
		float detail = 1.0 - smoothstep(0.35, 1.0, px / path_tooth_size);
		float front = mix(0.3, path_teeth(path.y, 0.0), detail) * path_tooth_length;
		float back = mix(0.3, path_teeth(path.y, 0.47), detail) * path_tooth_length + path_lip_length;
		float aa = max(px, 0.004) * 0.75;
		float lip = smoothstep(-aa, aa, path.x - front);
		float dirt = smoothstep(-aa, aa, path.x - max(front, back));

		vec2 w = uv * _vertex_spacing;
		float mix_b = path_mix.y / max(path_mix.x + path_mix.y, 1e-4);
		vec3 d_col = vec3(0.0);
		if (mix_b < 0.999) {
			d_col += path_albedo(path_texture_a, w, base_ddx.xz, base_ddy.xz) * (1.0 - mix_b);
		}
		if (mix_b > 0.001) {
			d_col += path_albedo(path_texture_extra, w, base_ddx.xz, base_ddy.xz) * mix_b;
		}
		d_col *= path_tint;
		// Manchas grandes en metros del mundo: rompen la repetición de la textura.
		d_col *= 1.0 + (path_noise(w * 0.45) * 0.65 + path_noise(w * 1.3 + 9.0) * 0.35 - 0.5) * 2.0 * path_variation;
		float wide = path_shade_width * mix(0.85, 1.15, path_noise(w * 1.1 + 31.0));
		d_col *= mix(path_shade_color, vec3(1.0), smoothstep(0.02, wide, path.x));

		mat.albedo_height.rgb = mix(mix(mat.albedo_height.rgb, mat.albedo_height.rgb * path_lip_color, lip), d_col, dirt);
		mat.normal_rough = mix(mat.normal_rough, vec4(0.0, 1.0, 0.0, 0.95), dirt);
		mat.normal_map_depth *= 1.0 - dirt;
		mat.ao = mix(mat.ao, 1.0, dirt);
	}

	// Cara de tierra de los desniveles marcados
	float ledge_rise = max(max(h[0], h[1]), max(h[2], h[3])) - min(min(h[0], h[1]), min(h[2], h[3]));
	if (ledge_enabled && bilerp && ledge_rise >= ledge_min_height) {
		vec4 height;
		vec4 sides = ledge_sides(index_id, height);
		if (dot(sides, vec4(1.0)) == 2.0) {
			vec2 f = fract(uv);
			// s: avance por el tramo, de la casilla «from» a la «to». down: metros desde
			// el borde de arriba. span: largo del tramo.
			float s;
			float down;
			float span = 1.0;
			vec2 from;
			vec2 to;
			// Franjas contadas en medias vueltas: enteras en cada lado de casilla.
			int turns = ledge_columns;
			int start;
			if (sides.x + sides.z == 2.0) {
				s = f.y;
				down = height.y > height.x ? 1.0 - f.x : f.x;
				from = vec2(0.0, -1.0);
				to = vec2(0.0, 1.0);
				start = int(index_id.y) * ledge_columns;
			} else if (sides.y + sides.w == 2.0) {
				s = f.x;
				down = height.w > height.x ? 1.0 - f.y : f.y;
				from = vec2(-1.0, 0.0);
				to = vec2(1.0, 0.0);
				start = int(index_id.x) * ledge_columns;
			} else {
				// Esquina: la cara gira alrededor del vértice que comparten los dos lados.
				vec2 pivot = sides.yz;
				vec2 d = abs(f - pivot);
				float pivot_height = sides.y > 0.0 ? (sides.z > 0.0 ? height.z : height.y) : (sides.z > 0.0 ? height.w : height.x);
				float other_height = sides.y > 0.0 ? (sides.z > 0.0 ? height.x : height.w) : (sides.z > 0.0 ? height.y : height.z);
				s = atan(d.y, d.x) * 2.0 / PI;
				down = pivot_height > other_height ? length(d) : 1.0 - length(d);
				span = 0.85;
				from = vec2(0.0, pivot.y * 2.0 - 1.0);
				to = vec2(pivot.x * 2.0 - 1.0, 0.0);
				start = int(index_id.y + pivot.y) * ledge_columns;
				int end = int(index_id.x + pivot.x) * ledge_columns;
				turns -= (start + turns - end) & 1;
			}
			s = clamp(s, 0.0, 1.0);
			down *= _vertex_spacing;
			span *= _vertex_spacing;

			float px = max(length(base_ddx.xz), length(base_ddy.xz));
			float aa = max(px, 0.004) * 0.75;
			float detail = 1.0 - smoothstep(0.35, 1.0, px / ledge_tooth_size);
			vec4 teeth = vec4(ledge_teeth(s, span, index_id, 1.3), ledge_teeth(s, span, index_id, 2.9),
				ledge_teeth(s, span, index_id, 7.1), ledge_teeth(s, span, index_id, 5.3));
			teeth = mix(vec4(0.4), teeth, detail) * ledge_tooth_length;

			// Distancia hasta la punta del desnivel, si acaba en esta casilla.
			float tip = 1e3;
			if (!ledge_crosses(index_id + from)) {
				tip = s * span;
			}
			if (!ledge_crosses(index_id + to)) {
				tip = min(tip, (1.0 - s) * span);
			}
			// Contorno de arriba, que en la punta baja en curva hasta el suelo.
			// rim: metros hacia dentro. turn: 0 arriba, 1 en el costado de la punta.
			vec2 inner = vec2(tip - ledge_fringe_width * 0.5, down - ledge_top);
			vec2 bend = max(ledge_end_radius - inner, vec2(0.0));
			float rim = ledge_end_radius - length(bend) + max(min(inner.x, inner.y) - ledge_end_radius, 0.0);
			float turn = bend.x / max(length(bend), 1e-4);
			float thin = mix(1.0, 0.35, turn);

			// Franjas: anchas las claras, estrechas las oscuras, y algo irregulares.
			vec2 w = uv * _vertex_spacing;
			float phase = 0.5 * (float(start & 1) + s * float(turns));
			phase += ledge_irregularity * (0.24 * (ledge_hash(index_id + 4.7) - 0.5) * sin(TAU * s) + 0.14 * (path_noise(w * 2.3) - 0.5));
			float column = pow(0.5 + 0.5 * cos(TAU * phase), 0.6);
			// Unas franjas oscuras se marcan más que otras; el valor va por lado de casilla.
			vec2 center = index_id * 2.0 + 1.0;
			float strength = mix(ledge_hash(center + from), ledge_hash(center + to), smoothstep(0.0, 1.0, s));
			column = 1.0 - (1.0 - column) * mix(1.0, 0.35 + 0.65 * strength, ledge_irregularity);
			float grain = path_noise(w * 8.0) * 0.6 + path_noise(w * 21.0) * 0.4 - 0.5;
			vec3 soil = mix(ledge_dark_color, ledge_light_color, clamp(column + grain * 0.4, 0.0, 1.0));
			// Sombra bajo la hierba, con el borde ondulado siguiendo las franjas.
			float edge = (ledge_shadow_width * mix(1.3, 0.85, column) + teeth.w - 0.4 * ledge_tooth_length) * thin;
			float shadow = 1.0 - smoothstep(edge - 0.025, edge + 0.05, rim);
			soil = mix(soil, mix(ledge_shadow_color, soil, 0.12), shadow);
			soil *= mix(0.88, 1.0, smoothstep(edge, edge + 0.22, rim));

			float fringe = smoothstep(-aa, aa, rim + (ledge_fringe_width + teeth.x - 0.04) * thin)
				* (1.0 - smoothstep(ledge_bottom - 0.25, ledge_bottom - 0.08, down));
			float face = smoothstep(-aa, aa, rim - (teeth.y - 0.04) * thin)
				* (1.0 - smoothstep(-aa, aa, down - (ledge_bottom - teeth.z)));
			// Hojas de abajo, más claras justo donde pisan la tierra.
			float foot = smoothstep(ledge_bottom - ledge_tooth_length, ledge_bottom, down)
				* (1.0 - smoothstep(ledge_bottom, ledge_bottom + 0.1, down))
				* smoothstep(0.0, 0.1, rim) * (path.x > -0.02 ? 0.0 : 1.0);

			vec3 grass = mat.albedo_height.rgb;
			grass = mix(grass, grass * (path.x > -0.02 ? path_shade_color : ledge_fringe_color), fringe);
			grass = mix(grass, grass * vec3(1.35, 1.25, 0.7), foot);
			mat.albedo_height.rgb = mix(grass, soil, face);
			mat.normal_rough = mix(mat.normal_rough, vec4(0.0, 1.0, 0.0, 0.95), face);
			mat.normal_map_depth *= 1.0 - face;
			mat.ao = mix(mat.ao, 1.0, face);
		}
	}

	vec3 normal_map = fma(normalize(mat.normal_rough.xzy), vec3(0.5), vec3(0.5));
	float distant_normal_amplifier = clamp(max(length(base_ddx.xz), length(base_ddy.xz)), 1., distant_normal_scale);
	mat.normal_map_depth *= distant_normal_amplifier;

	
	// Wetness/roughness modifier, converting 0 - 1 range to -1 to 1 range, clamped to Godot roughness values 
	float wetness = fma(color_map.a, -2., 1.);
	float roughness = clamp(mat.normal_rough.a - wetness, 0., 1.);
	
	// Specular w/ non-light-facing suppression. Apply wetness after so it reflects the sky after sunset
	float terrain_facing_light = clamp(dot(w_normal, normalize(_light_direction)), 0.0, 1.0);
	float specular = 1. - mat.normal_rough.a;
	specular *= mix(0.0, 1.0, terrain_facing_light);
	specular = clamp(specular + wetness, 0., 1.);

	// Apply PBR
	ALBEDO = mat.albedo_height.rgb * color_map.rgb;
	ROUGHNESS = roughness;
	SPECULAR = specular;
	// Repack final normal map value
	NORMAL_MAP = normal_map;
	NORMAL_MAP_DEPTH = mat.normal_map_depth;
	AO = clamp(mat.ao, 0., 1.);
	AO_LIGHT_AFFECT = mat.ao_affect;


}

