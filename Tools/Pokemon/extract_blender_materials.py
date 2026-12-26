# Uso: blender -b pmXXXX.blend --python extract_blender_materials.py -- <salida>/pmXXXX
# Blender background: extrae materiales ScVi y guarda imagenes empaquetadas.
import bpy, json, os, re, sys
argv = sys.argv[sys.argv.index('--')+1:]
outdir = argv[0]
texdir = os.path.join(outdir, 'textures'); os.makedirs(texdir, exist_ok=True)
def val(s):
    v = getattr(s, 'default_value', None)
    try: return [round(x, 6) for x in v]
    except TypeError: return round(v, 6) if isinstance(v, float) else v
def src_image(sock):
    for l in sock.links:
        n = l.from_node
        if n.type == 'TEX_IMAGE' and n.image: return n.image, l.from_socket.name
    return None, None
saved = {}
def save(img):
    base = os.path.basename(img.filepath.replace(chr(92),'/')) or (img.name + '.png')
    if base in saved: return base
    path = os.path.join(texdir, base)
    if img.packed_file:
        data = img.packed_file.data
        if data[:8] != b'\x89PNG\r\n\x1a\n': base = base + '.bin'
        open(path, 'wb').write(data)
    else:
        src = bpy.path.abspath(img.filepath)
        if os.path.exists(src): open(path,'wb').write(open(src,'rb').read())
        else: return 'MISSING:' + base
    saved[base] = True
    return base
def upstream_image(sock):
    # Primera imagen aguas arriba de una entrada (p. ej. normal: textura → Separate → Combine → Normal Map).
    stack = [l.from_node for l in sock.links]; seen = set()
    while stack:
        x = stack.pop()
        if x in seen: continue
        seen.add(x)
        if x.type == 'TEX_IMAGE' and x.image: return x.image
        for i in x.inputs: stack += [l.from_node for l in i.links]
    return None
def half_mirrored(sock):
    # Media textura reflejada (cuerpos de Leyendas Z-A): la UV pasa por un Mapping con escala X = 2 antes de la textura.
    tex = next((l.from_node for l in sock.links if l.from_node.type == 'TEX_IMAGE'), None)
    stack = [l.from_node for l in tex.inputs['Vector'].links] if tex else []; seen = set()
    while stack:
        x = stack.pop()
        if x in seen: continue
        seen.add(x)
        if x.type == 'MAPPING': return abs(x.inputs['Scale'].default_value[0] - 2.0) < 1e-4
        for i in x.inputs: stack += [l.from_node for l in i.links]
    return False
def flat_group(nt):
    # Importador antiguo (p. ej. pm0001): los mismos nodos que el grupo ScVi* pero sueltos en el material. La cadena de
    # 4 MixRGB «Mix (Legacy)», «.001», «.002» y «.003» son las capas 1-4 (Color2) sobre el albedo; la máscara lym entra
    # por los factores. Devuelve un «grupo» equivalente para build_pokemon_assets.py, o None si no es ese caso.
    chain = [nt.nodes.get('Mix (Legacy)' + s) for s in ('', '.001', '.002', '.003')]
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is None or any(n is None or n.type != 'MIX_RGB' for n in chain): return None
    fac, c1, c2 = (lambda n: n.inputs[0]), (lambda n: n.inputs[1]), (lambda n: n.inputs[2])
    if any(c1(b).links[0].from_node != a if c1(b).is_linked else True for a, b in zip(chain, chain[1:])): return None
    alb = src_image(c1(chain[0]))[0]
    if alb is None: return None
    lym = upstream_image(fac(chain[0])) if fac(chain[0]).is_linked else None
    ref = lambda im: {'image': save(im), 'socket': 'Color'} if im else None
    ins = {'Albedo': ref(alb), 'Lym_color': ref(lym), 'NormalMap': ref(upstream_image(bsdf.inputs['Normal'])),
           'BaseColor': [1.0, 1.0, 1.0, 1.0], 'Mask_color': [1.0, 1.0, 1.0, 1.0]}
    for i, n in enumerate(chain): ins['BaseColorLayer%d' % (i + 1)] = val(c2(n))
    for key in ('Roughness', 'Metallic'):
        ins[key] = ref(upstream_image(bsdf.inputs[key])) if bsdf.inputs[key].is_linked else val(bsdf.inputs[key])
    # Brillo del ojo: 5.º mezclador, con máscara *_msk.png en el factor (vacía en pm0001).
    hl = nt.nodes.get('Mix (Legacy).004')
    if hl and fac(hl).is_linked and upstream_image(fac(hl)):
        ins['Mask'] = ref(upstream_image(fac(hl))); ins['Mask_color'] = val(c2(hl))
    # Oclusión: Multiply final entre el color y *_ao.png justo antes de Base Color.
    base = bsdf.inputs['Base Color']
    last = base.links[0].from_node if base.is_linked else None
    if last is not None and last.type == 'MIX_RGB' and last.blend_type == 'MULTIPLY':
        ao = [im for im in (src_image(c1(last))[0], src_image(c2(last))[0]) if im and im != alb]
        if ao: ins['AO'] = ref(ao[0])
    return {'tree': 'ScViEyeShader (nodos sueltos)' if lym else 'ScViShader (nodos sueltos)', 'inputs': ins}
def fire_group(nt):
    # Llama (material `fire`, p. ej. la cola de pm0004): la salida es un nodo Emission con dos capas lym (R punta, G base)
    # multiplicadas por un ruido animado con drivers `frame/N` en el Mapping (sube) y en W (cambia de forma).
    out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output), None)
    emi = out.inputs['Surface'].links[0].from_node if out and out.inputs['Surface'].is_linked else None
    noise = next((n for n in nt.nodes if n.type == 'TEX_NOISE'), None)
    ramp = next((n for n in nt.nodes if n.type == 'VALTORGB'), None)
    outer, inner = nt.nodes.get('Mix (Legacy)'), nt.nodes.get('Mix (Legacy).001')
    if emi is None or emi.type != 'EMISSION' or None in (noise, ramp, outer, inner): return None
    rate = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    speeds = {'Mapping': 0.0, 'Noise Texture': 0.0}
    for d in (nt.animation_data.drivers if nt.animation_data else []):
        k = re.fullmatch(r'frame\s*/\s*(-?[\d.]+)', d.driver.expression.strip())
        node = next((n for n in speeds if d.data_path.startswith('nodes["%s"]' % n)), None)
        if k and node: speeds[node] = abs(rate / float(k.group(1)))
    ref = lambda im: {'image': save(im), 'socket': 'Color'} if im else None
    elements = ramp.color_ramp.elements
    return {'tree': 'PokemonFire', 'inputs': {
        'Albedo': ref(src_image(outer.inputs[1])[0]), 'Lym_color': ref(upstream_image(outer.inputs[0])),
        'Outer': val(outer.inputs[2]), 'Inner': val(inner.inputs[2]), 'Strength': val(emi.inputs['Strength']),
        'NoiseScale': val(noise.inputs['Scale']), 'RiseSpeed': round(speeds['Mapping'], 4),
        'MorphSpeed': round(speeds['Noise Texture'], 4), 'Ramp': [round(elements[0].position, 4), round(elements[-1].position, 4)]}}
mats = {}
for m in bpy.data.materials:
    if not m.use_nodes or not m.node_tree: continue
    info = {'groups': [], 'images': {}}
    for n in m.node_tree.nodes:
        if n.type == 'GROUP' and n.node_tree:
            g = {'tree': n.node_tree.name, 'inputs': {}}
            for s in n.inputs:
                if s.is_linked:
                    img, out = src_image(s)
                    if img is None:
                        # p.ej. NormalMap via Combine Color: buscar imagen aguas arriba
                        stack=[l.from_node for l in s.links]; seen=set()
                        while stack:
                            x=stack.pop()
                            if x in seen: continue
                            seen.add(x)
                            if x.type=='TEX_IMAGE' and x.image: img=x.image; out='Color'; break
                            for i in x.inputs: stack += [l.from_node for l in i.links]
                    g['inputs'][s.name] = {'image': save(img) if img else None, 'socket': out}
                else:
                    g['inputs'][s.name] = val(s)
            if n.node_tree.name.startswith('PokemonShaderby'): g['half_mirrored'] = half_mirrored(n.inputs['Albedo'])
            info['groups'].append(g)
        elif n.type == 'BSDF_PRINCIPLED':
            info['principled'] = {s.name: ({'image': save(src_image(s)[0])} if s.is_linked and src_image(s)[0] else val(s)) for s in n.inputs if s.name in ('Base Color','Alpha','Roughness','Metallic','Normal','Emission Color','Emission Strength')}
        if n.type == 'TEX_IMAGE' and n.image:
            vec = [f'{l.from_node.node_tree.name if l.from_node.type == "GROUP" else l.from_node.bl_idname}:{l.from_socket.name}'
                   for l in n.inputs['Vector'].links]
            info['images'][n.name] = {'image': n.image.name, 'file': save(n.image), 'extension': n.extension,
                                      'vector': vec[0] if vec else None,
                                      'to': [f'{l.to_node.name}:{l.to_socket.name}' for o in n.outputs for l in o.links]}
    if not info['groups']:
        flat = fire_group(m.node_tree) or flat_group(m.node_tree)
        if flat: info['groups'].append(flat)
    info['blend_method'] = getattr(m, 'surface_render_method', None)
    mats[m.name] = info
objs = {o.name: [s.material.name if s.material else None for s in o.material_slots] for o in bpy.data.objects if o.type == 'MESH'}
# Mallas ocultas en Blender (ojo o expresión alternativa, etc.): se ocultan también en Godot al importar.
hidden = sorted(o.name for o in bpy.data.objects if o.type == 'MESH' and (o.hide_render or o.hide_get()))
json.dump({'blend': bpy.data.filepath, 'materials': mats, 'objects': objs, 'hidden_meshes': hidden, 'textures': sorted(saved)}, open(os.path.join(outdir, 'blender_materials.json'), 'w'), indent=1)
print('OK', len(mats), len(saved))
