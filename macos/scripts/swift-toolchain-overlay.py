#!/usr/bin/env python3
"""Work around stale CLT module maps using a build-local VFS overlay, never edit the SDK."""
import json,subprocess
from pathlib import Path
root=Path(__file__).resolve().parents[1]
build=root/'.build';build.mkdir(exist_ok=True)
toolchain=Path(subprocess.check_output(['xcrun','--find','swiftc'],text=True).strip()).parent.parent
old=toolchain/'include/swift/module.modulemap';new=toolchain/'include/swift/bridging.modulemap'
roots=[]
if old.exists() and new.exists() and 'module SwiftBridging' in old.read_text() and 'module SwiftBridging' in new.read_text():
    empty=build/'empty.modulemap';empty.write_text('// Duplicate obsolete SwiftBridging definition hidden only for this build.\n')
    roots.append({'type':'file','name':str(old),'external-contents':str(empty)})
overlay=build/'toolchain-overlay.json'
overlay.write_text(json.dumps({'version':0,'roots':roots}))
print(overlay)
