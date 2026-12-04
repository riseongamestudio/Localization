"""Download the pinned, licensed test fonts outside the package checkout."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import shutil
import urllib.request

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output', type=Path, required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
output = args.output.resolve()
if output.is_relative_to(root):
    raise SystemExit('Acceptance fonts must stay outside the package checkout.')
rows = json.loads((root / 'Documentation~/AcceptanceFonts.json').read_text(encoding='utf-8'))
output.mkdir(parents=True, exist_ok=True)
for row in rows:
    destination = output / (row['family'] + '.ttf')
    if destination.exists():
        data = destination.read_bytes()
    else:
        request = urllib.request.Request('https://api.github.com/repos/google/fonts/git/blobs/' + row['gitBlob'], headers={'Accept': 'application/vnd.github.raw+json', 'User-Agent': 'RiseOn-Localization-Acceptance'})
        with urllib.request.urlopen(request, timeout=120) as response:
            data = response.read(32 * 1024 * 1024 + 1)
        if data.startswith(b'{'):
            data = base64.b64decode(json.loads(data)['content'])
    if len(data) != row['bytes'] or hashlib.sha256(data).hexdigest() != row['sha256']:
        raise SystemExit('Pinned test font mismatch: ' + row['family'])
    if not destination.exists():
        destination.write_bytes(data)
    shutil.copyfile(root / 'Documentation~' / row['licenseFile'], output / (row['family'] + '-OFL.txt'))
    print(row['family'] + ': verified ' + row['sha256'])
