#!/usr/bin/env python3
import plistlib,re,sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
version=re.search(r'AssemblyFileVersion\("([0-9.]+)"\)',(root/'App.cs').read_text()).group(1)
parts=version.split('.')
if len(parts)==4 and parts[-1]=='0': parts.pop()
version='.'.join(parts)
mac_version=(root/'macos/VERSION').read_text().strip()
if not re.fullmatch(r'[0-9]+(?:\.[0-9]+){1,3}',mac_version): raise SystemExit('Invalid macOS version')
version=mac_version
path=Path(sys.argv[1]);info=plistlib.loads(path.read_bytes())
info['CFBundleShortVersionString']=version;info['CFBundleVersion']=version
path.write_bytes(plistlib.dumps(info))
print('Version',version)
