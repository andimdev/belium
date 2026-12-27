# Sombras de nubes (29-11-2026)

**Archivos:** `Shaders/cloud_shadows.gdshader`, `Scripts/World/cloud_shadows_3d.gd` (clase `CloudShadows3D`), nodo `World/Systems/CloudShadows` en `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`.

## Cómo funciona
- Es un pase de pantalla completa, igual que la niebla de Sky3D: lee el depth buffer, reconstruye la posición de cada píxel y lanza un rayo hacia el sol (de día) o la luna (de noche) hasta la capa de nubes.
- En ese punto calcula la **misma densidad de cúmulos que dibuja `SkyMaterial.gdshader`**: mismo ruido (`noiseClouds.png`), cobertura, grosor, absorción, frecuencia, tamaño y viento. También suma un velo muy suave de los cirros.
- El script copia cada frame esos parámetros desde el material del cielo de Sky3D, junto con la dirección y la energía de `SunLight` y `MoonLight`. Si cambias las nubes, el viento o la hora en Sky3D, las sombras cambian solas.
- La sombra multiplica la imagen final, así que afecta a terreno, casas, árboles, hierba, personaje y estanque, sin tocar sus materiales. El cielo no se oscurece.
- Las caras que no miran al astro se oscurecen menos (`back_face_strength`), y con el astro muy bajo la sombra se apaga suavemente.
- Orden de dibujo: prioridad 90, después del agua (0) y antes de la niebla de Sky3D (100).

## Ajustes (Inspector del nodo CloudShadows)
| Ajuste | Valor | Qué hace |
|---|---|---|
| cloud_altitude | 60 m | Altura de la capa. Con el sol bajo, más alta = sombra más desplazada |
| pattern_scale | 2.0 | Tamaño en el suelo (1 = escala física, >1 nubes más pequeñas) |
| speed_multiplier | 1.0 | Velocidad respecto al viento de Sky3D |
| day_strength / night_strength | 0.575 / 0.207 | Oscurecimiento máximo (bajo = más transparente) |
| shadow_tint | azul suave | Tono de la sombra (blanco = gris neutro) |
| stylize, edge_low, edge_high | 0.70, 0.12, 0.62 | 0 = difusa realista, 1 = mancha limpia de dibujo animado |
| cirrus_strength | 0.12 | Velo de los cirros |
| enabled | sí | Apaga el efecto completo |

Coste: 5 pasos × 4 octavas por astro activo, en un solo pase de pantalla (sin texturas nuevas).
