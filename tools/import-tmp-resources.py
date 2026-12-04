"""Import the copied project's own pinned TMP resources before its next Unity launch."""
import argparse
from pathlib import Path
import tarfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--project', type=Path, required=True)
args = parser.parse_args()
project = args.project.resolve(strict=True)
if not (project / 'LocalPackages/com.riseon.localization/package.json').is_file():
    raise SystemExit('Use a disposable sandbox containing the copied Localization package.')
archives = list((project / 'Library/PackageCache').glob('com.unity.ugui@*/Package Resources/TMP Essential Resources.unitypackage'))
if len(archives) != 1:
    raise SystemExit('Compile once to resolve exactly one pinned uGUI package before importing TMP resources.')
assets = project / 'Assets'
count = 0
with tarfile.open(archives[0], 'r:gz') as archive:
    members = {member.name: member for member in archive.getmembers()}
    for name, member in members.items():
        if not name.endswith('/pathname'):
            continue
        relative = archive.extractfile(member).read().decode('utf-8').rstrip('\0\r\n')
        target = (project / relative).resolve()
        if not target.is_relative_to(assets):
            raise SystemExit('TMP resource path escapes Assets: ' + relative)
        prefix = name.rsplit('/', 1)[0]
        asset = members.get(prefix + '/asset')
        meta = members.get(prefix + '/asset.meta')
        if asset is None:
            target.mkdir(parents=True, exist_ok=True)
        else:
            target.parent.mkdir(parents=True, exist_ok=True)
            if not target.exists():
                target.write_bytes(archive.extractfile(asset).read())
                count += 1
        meta_path = Path(str(target) + '.meta')
        if meta is not None and not meta_path.exists():
            meta_path.write_bytes(archive.extractfile(meta).read())
print('Imported official pinned TMP Essential Resources files:', count)
