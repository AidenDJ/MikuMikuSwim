"""Read original PMX material slots and list companion normal/PBR images."""
import json
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MODELS = Path('G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models')
MAP = re.compile(r'(?:_normal(?:gl|dx|_gl|_dx)?|_nrm|_nor|_n|_roughness|_metallic|_orm|_rmo|_rma|_ao)(?:_\d{2}_\d{2}_\d{4})?\.(?:png|jpe?g|tga|dds|bmp)$', re.I)


def read_materials(path):
    with path.open('rb') as f:
        if f.read(4) != b'PMX ':
            raise ValueError('Not PMX')
        f.read(4)
        header = f.read(f.read(1)[0])
        encoding = 'utf-16-le' if header[0] == 0 else 'utf-8'

        def integer():
            return struct.unpack('<i', f.read(4))[0]

        def text():
            return f.read(integer()).decode(encoding, errors='replace')

        def index(size):
            return struct.unpack({1: '<b', 2: '<h', 4: '<i'}[size], f.read(size))[0]

        model_name, english_name, comment, english_comment = [text() for _ in range(4)]
        for _ in range(integer()):
            f.seek(32 + 16 * header[1], 1)
            kind = f.read(1)[0]
            size = {0: header[5], 1: 2 * header[5] + 4,
                    2: 4 * header[5] + 16, 3: 2 * header[5] + 40,
                    4: 4 * header[5] + 16}[kind]
            f.seek(size + 4, 1)
        f.seek(integer() * header[2], 1)
        textures = [text() for _ in range(integer())]
        result = []
        for _ in range(integer()):
            name, english = text(), text()
            f.seek(65, 1)
            diffuse, sphere = index(header[3]), index(header[3])
            f.read(1)
            shared = f.read(1)[0]
            f.seek(1 if shared else header[3], 1)
            memo = text()
            surfaces = integer()
            result.append(dict(name=name, english=english,
                               diffuse=textures[diffuse] if 0 <= diffuse < len(textures) else '',
                               memo=memo, surfaces=surfaces))
        return dict(name=model_name, comment=comment, materials=result)


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    output = []
    for folder in sorted(MODELS.iterdir()):
        if not folder.is_dir():
            continue
        maps = [p for p in folder.rglob('*') if p.is_file() and MAP.search(p.name)]
        if not maps:
            continue
        models = []
        for pmx in folder.rglob('*.pmx'):
            try:
                models.append(dict(file=str(pmx.relative_to(folder)), **read_materials(pmx)))
            except Exception as error:
                models.append(dict(file=str(pmx.relative_to(folder)), error=str(error)))
        output.append(dict(folder=folder.name, maps=[str(p.relative_to(folder)) for p in maps], models=models))
        print(folder.name, 'maps=', len(maps), 'pmx=', len(models))
    destination = ROOT / 'build/native-vrm-support/pmx-normal-inventory.json'
    destination.write_text(json.dumps(output, ensure_ascii=False, indent=2), encoding='utf-8')
    print('Report:', destination)


if __name__ == '__main__':
    main()
