# Uso: blender -b pmXXXX.blend --python extract_blender_materials.py -- <salida>/pmXXXX
# Blender background: extrae materiales ScVi y guarda imagenes empaquetadas.
import bpy, json, os, sys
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
            info['groups'].append(g)
        elif n.type == 'BSDF_PRINCIPLED':
            info['principled'] = {s.name: ({'image': save(src_image(s)[0])} if s.is_linked and src_image(s)[0] else val(s)) for s in n.inputs if s.name in ('Base Color','Alpha','Roughness','Metallic','Normal','Emission Color','Emission Strength')}
        if n.type == 'TEX_IMAGE' and n.image:
            vec = [f'{l.from_node.node_tree.name if l.from_node.type == "GROUP" else l.from_node.bl_idname}:{l.from_socket.name}'
                   for l in n.inputs['Vector'].links]
            info['images'][n.name] = {'image': n.image.name, 'file': save(n.image), 'extension': n.extension,
                                      'vector': vec[0] if vec else None,
                                      'to': [f'{l.to_node.name}:{l.to_socket.name}' for o in n.outputs for l in o.links]}
    info['blend_method'] = getattr(m, 'surface_render_method', None)
    mats[m.name] = info
objs = {o.name: [s.material.name if s.material else None for s in o.material_slots] for o in bpy.data.objects if o.type == 'MESH'}
# Mallas ocultas en Blender (ojo o expresión alternativa, etc.): se ocultan también en Godot al importar.
hidden = sorted(o.name for o in bpy.data.objects if o.type == 'MESH' and (o.hide_render or o.hide_get()))
json.dump({'blend': bpy.data.filepath, 'materials': mats, 'objects': objs, 'hidden_meshes': hidden, 'textures': sorted(saved)}, open(os.path.join(outdir, 'blender_materials.json'), 'w'), indent=1)
print('OK', len(mats), len(saved))
