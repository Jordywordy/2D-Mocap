# compiles against the real Unity 6000.7 assemblies staged in /root/build/refs
P="/home/user/2d-mocap/2D Mocap"; R=/root/build/refs; O=/tmp/m2d; mkdir -p $O
CSC="dotnet /usr/lib/dotnet/sdk/8.0.134/Roslyn/bincore/csc.dll"
ENG=$(ls $R/UnityEngine.*.dll $R/UnityEngine.dll | grep -v TestRunner | sed 's/^/-r:/'); EDI=$(ls $R/UnityEditor*.dll | grep -v TestRunner | sed 's/^/-r:/')
C="-nologo -noconfig -nostdlib -langversion:9 -t:library -r:$R/netstandard.dll -r:$R/Unity.Scripting.dll -nowarn:1701,1702 -warn:4 -define:UNITY_6000_0_OR_NEWER;UNITY_2022_3_OR_NEWER"
go() { echo "== $1"; shift; $CSC $C "$@" 2>&1 | grep -E 'error|warning' | sort -u | cut -c1-260; }
go Runtime $ENG -out:$O/Mocap2D.dll "$P"/Runtime/*.cs
if ls "$P"/Editor/*.cs >/dev/null 2>&1; then go Editor -define:UNITY_EDITOR $ENG $EDI -r:$O/Mocap2D.dll -out:$O/Mocap2D.Editor.dll "$P"/Editor/*.cs; fi
if ls "$P"/Tests/*.cs >/dev/null 2>&1; then go Tests -define:UNITY_EDITOR $ENG $EDI -r:$R/nunit.framework.dll -r:/usr/lib/dotnet/packs/NETStandard.Library.Ref/2.1.0/ref/netstandard2.1/mscorlib.dll -r:$O/Mocap2D.dll -out:$O/T.dll "$P"/Tests/*.cs; fi
if ls "$P"/ToolkitBridge/*.cs >/dev/null 2>&1; then go Toolkit "-define:UNITY_EDITOR;MOCAP_WEAPONS" $ENG $EDI -r:$O/Mocap2D.dll -r:$O/Mocap2D.Editor.dll -r:/root/build/out/Metroidvania.Movement.dll -out:$O/Mocap2D.Toolkit.dll "$P"/ToolkitBridge/*.cs; fi
