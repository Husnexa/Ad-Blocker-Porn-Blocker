"""Makes src/AdBlocker.Pages/Eye/judge.bin from model.safetensors of Marqo/nsfw-image-detection-384 (Apache 2.0): one byte for each
weight with a scale for each row, everything else as it is. python make_judge.py <model.safetensors> <judge.bin>"""
import json, struct, sys
import numpy as np
raw = open(sys.argv[1], 'rb').read(); n = struct.unpack('<Q', raw[:8])[0]; plan = json.loads(raw[8:8 + n]); plan.pop('__metadata__', None)
def get(k):
    a, b = plan[k]['data_offsets']; return np.frombuffer(raw[8 + n + a:8 + n + b], '<f4').reshape(plan[k]['shape'])
out = bytearray()
def plain(k): out.extend(get(k).astype('<f4').tobytes())
def rows(k):
    w = get(k); w = w.reshape(w.shape[0], -1); s = np.abs(w).max(1) / 127; s[s == 0] = 1
    out.extend(s.astype('<f4').tobytes()); out.extend(np.rint(w / s[:, None]).astype(np.int8).tobytes())
def layer(k): rows(k + '.weight'); plain(k + '.bias')
plain('cls_token'); plain('pos_embed'); layer('patch_embed.proj')
for i in range(12):
    b = f'blocks.{i}.'
    for k in ('norm1.weight', 'norm1.bias'): plain(b + k)
    layer(b + 'attn.qkv'); layer(b + 'attn.proj')
    for k in ('norm2.weight', 'norm2.bias'): plain(b + k)
    layer(b + 'mlp.fc1'); layer(b + 'mlp.fc2')
plain('norm.weight'); plain('norm.bias'); layer('head')
open(sys.argv[2], 'wb').write(out); print(len(out))
