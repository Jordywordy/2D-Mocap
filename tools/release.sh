# release.sh <version> "<message>": packs, copies to the project files, commits and pushes
set -e; cd "$(dirname "$0")/.."; V=$1
python3 - <<'P'
g=open('2D Mocap/How to use.md').read(); v=g.split('\n')[0].split()[-1]
head=f'''# 2D Mocap

## Install it
Download **Install/2D Mocap {v}.unitypackage** from this page, open your Unity 6 project, then double-click the file and press **Import**.
To build that file from this repository: `python3 tools/pack.py "2D Mocap.unitypackage"`. Checks: `tools/compile.sh`.

## What it does
'''
open('README.md','w').write(head+g.split('\n',1)[1])
P
test ! -e "Install/2D Mocap $V.unitypackage"
python3 tools/pack.py "Install/2D Mocap $V.unitypackage"
cp -n "Install/2D Mocap $V.unitypackage" /mnt/project-files/2d-mocap/; cp "2D Mocap/How to use.md" "/mnt/project-files/2d-mocap/2D Mocap $V how to use.md"
git add -A; git commit -qm "2D Mocap $V: $2

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_01Kj1zefgDcfPxmixB3QeNoJ"; git push 2>&1 | tail -1
tar tzf "Install/2D Mocap $V.unitypackage" | grep -c pathname; ls -la /mnt/project-files/2d-mocap
