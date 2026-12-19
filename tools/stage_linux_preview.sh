#!/usr/bin/env bash
# Stage a separate copy of the native Linux 0.35 depot. Never starts the game.
set -euo pipefail

fail() { printf 'NOVR: %s\n' "$*" >&2; exit 1; }
[[ $# == 2 && -n $1 && -n $2 ]] || fail "Usage: $0 CLEAN_LINUX_GAME_DIR NEW_DESTINATION"
game=$(realpath -e -- "$1")
parent=$(realpath -e -- "$(dirname -- "$2")") || fail "The destination's parent must exist."
dest=$parent/$(basename -- "$2")
[[ ! -e $dest && ! -L $dest ]] || fail "Destination already exists: $dest"
[[ $dest != "$game/"* ]] || fail "Choose a destination outside the original game."
[[ $dest != *:* ]] || fail "Choose a path without ':' for the Linux library search path."
[[ -f $game/NuclearOption.x86_64 && -f $game/build-hash.txt && $(<"$game/build-hash.txt") == 880a413eebfc ]] ||
    fail "Expected the clean Nuclear Option 0.35 Linux depot (2168682, build 880a413eebfc)."

script=$(realpath -e -- "$0")
payload=$(dirname -- "$script")/../payload
provider=$(dirname -- "$script")/../provider
novr=BepInEx/plugins/NOVR
data=NuclearOption_Data
manifest=UnitySubsystems/LinuxXR/UnitySubsystemsManifest.json
for file in "$novr"/{NOVR.dll,version.txt} "$data"/Managed/Unity.XR.{Management,OpenXR}.dll "$data/$manifest"; do
    [[ -s $payload/$file ]] || fail "Missing package file: payload/$file"
done
[[ -d $payload/$novr/Assets && -d $payload/$novr/ThirdParty ]] || fail "Missing NOVR Assets or ThirdParty directory."
check_tree() {
    local unusual
    unusual=$(find "$1" ! -type d ! -type f -print -quit)
    [[ -z $unusual ]] || fail "Unexpected link or special file: $unusual"
}
check_tree "$game"
check_tree "$payload"
check_tree "$provider"
[[ $(<"$payload/$novr/version.txt") == 0.5.0.11 ]] || fail "Wrong managed plugin version."
[[ -s $provider/LinuxXR-NOVR-source.tar.gz ]] || fail "Missing LinuxXR source bundle."
provider_sha=7f9c756529c6229733c4223c4d1e3e95f4e00d24e343f22ba6a5dff6cba786b0
(cd "$provider" && printf '%s  libLinuxXR.so\n' "$provider_sha" | sha256sum --check -) ||
    fail "Missing or altered NOVR LinuxXR provider."
timeline="$provider/NOVR-Timeline"
for file in enable.sh novr-timeline.json LICENSE timeline.c build.sh; do
    [[ -s "$timeline/$file" ]] || fail "Missing Vulkan layer file: $file"
done
timeline_sha=d8eca761a6010f2ec35973303760d99a33c1ec46a40e4a1cfdcbf794fc978d5a
(cd "$timeline" && printf '%s  libNOVRTimeline.so\n' "$timeline_sha" | sha256sum --check -) ||
    fail "Missing or altered SteamVR Vulkan layer."

# Work next to the destination so the finished copy can be renamed into place.
tmp=$(mktemp -d -- "$parent/.novr-stage.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
trap 'exit 1' HUP INT TERM

fetch_archive() {
    local supplied=$1 url=$2 file=$3 digest=$4
    if [[ -n $supplied ]]; then
        [[ -f $supplied ]] || fail "Missing local archive: $supplied"
        cp -- "$supplied" "$tmp/$file"
    else
        curl --fail --location --proto '=https' --retry 2 --output "$tmp/$file" "$url"
    fi
    (cd "$tmp" && printf '%s  %s\n' "$digest" "$file" | sha256sum --check -) ||
        fail "SHA-256 mismatch for $file."
}

fetch_archive "${NOVR_BEPINEX_ZIP:-}" \
    https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_linux_x64_5.4.23.6.zip \
    bepinex.zip f8ac87a97fb1ef85451c04ace1fddb7dd7eb0b079c179b989d6bc462c98bd365
fetch_archive "${NOVR_LINUXXR_TGZ:-}" \
    https://github.com/Tyroonis/UnityXR-Linux/releases/download/v0.3.3/com.tyroonis.xr.linuxopenxr-0.3.3.tgz \
    linuxxr.tgz fe3c497f8b057a78af563942684b0ea2bba02bd4196b44d9bb4ef83b1329503c

copy=$tmp/game
printf 'Copying and checking the native depot...\n'
cp -R --reflink=auto -- "$game" "$copy"
check_tree "$copy"
# Sorted relative names and SHA-256 records of all 303 files in manifest
# 8424736609122966542. Check the actual copy before overlaying any files.
fingerprint=$(
    cd "$copy"
    export LC_ALL=C
    find . -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum
)
[[ ${fingerprint%% *} == 2b02ad59330addc3c8c013150020364ecd53a0d0081a55a16209768630b5e37d ]] ||
    fail "Files differ from the clean Linux depot. Check for extra files, other mods or a different build."

chmod -R u+rwX "$copy"
unzip -oq "$tmp/bepinex.zip" -d "$copy"
tar -xzf "$tmp/linuxxr.tgz" -C "$tmp" package/LICENSE.md package/Runtime/Native~/
plugins=$copy/$data/Plugins/x86_64
cp "$tmp/package/Runtime/Native~/"* "$plugins/"
cp "$provider/libLinuxXR.so" "$plugins/"
mkdir -p "$plugins/NOVR-Timeline"
cp "$timeline"/{enable.sh,novr-timeline.json,libNOVRTimeline.so,LICENSE} "$plugins/NOVR-Timeline/"
cp "$tmp/package/LICENSE.md" "$plugins/LICENSE-LinuxXR.md"
mkdir -p "$copy/BepInEx/config" "$copy/$novr" "$copy/$data/UnitySubsystems/LinuxXR"
cp -R "$payload/$novr/"{NOVR.dll,version.txt,Assets,ThirdParty} "$copy/$novr/"
cp "$payload/$data/Managed/"Unity.XR.{Management,OpenXR}.dll "$copy/$data/Managed/"
cp "$payload/$data/$manifest" "$copy/$data/$manifest"
printf '\nxr-sdk-pre-init=LinuxXR\n' >> "$copy/$data/boot.config"
printf '2168680\n' > "$copy/steam_appid.txt"

cat > "$copy/run-native.sh" <<'LAUNCHER'
#!/usr/bin/env bash
set -euo pipefail

# Resolve the system runtime and SteamVR registration before isolating Unity settings.
mode=vr
args=()
for arg in "$@"; do
    case "$arg" in
        --flat|-novr-flat) mode=flat ;;
        *) args+=("$arg") ;;
    esac
done
runtime=${XR_RUNTIME_JSON:-}
if [[ -z $runtime ]]; then
    for steam in "${XDG_DATA_HOME:-$HOME/.local/share}/Steam" "$HOME/.steam/steam" "$HOME/.steam/root"; do
        runtime=$steam/steamapps/common/SteamVR/steamxr_linux64.json
        [[ -f $runtime ]] && break
    done
fi
if [[ -r $runtime && -f $runtime ]]; then
    runtime=$(realpath -e -- "$runtime")
    export XR_RUNTIME_JSON="$runtime" LINUXXR_RUNTIME="$runtime"
else
    runtime=
fi
export VR_PATHREG_OVERRIDE="${VR_PATHREG_OVERRIDE:-${XDG_CONFIG_HOME:-$HOME/.config}/openvr/openvrpaths.vrpath}"

cd -- "$(dirname -- "$(realpath -e -- "$0")")"
export XDG_CONFIG_HOME="$PWD/config" XDG_CACHE_HOME="$PWD/cache"
mkdir -p "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME" "$PWD/logs"
export SteamAppId=2168680 SteamGameId=2168680
export NOVR_DESKTOP_MIRROR="${NOVR_DESKTOP_MIRROR:-1}"
# AnyCPU contains the game's libsteam_api.so, incompatible with SteamVR's vrserver.
export LD_LIBRARY_PATH="$PWD/NuclearOption_Data/Plugins/x86_64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
digest=$(sha256sum NuclearOption_Data/Plugins/x86_64/libLinuxXR.so)
export NOVR_PROVIDER_SHA256="${digest%% *}"
while true; do
    if [[ $mode == vr && -z $runtime ]]; then
        printf 'Cannot find SteamVR. Set XR_RUNTIME_JSON to your native OpenXR runtime manifest.\n' >&2
        exit 1
    fi
    session=$(mktemp -d "$PWD/logs/$mode-XXXXXXXX")
    export NOVR_RESTART_REQUEST="$session/request" NOVR_LAUNCH_MODE="$mode"
    printf 'Starting %s. Player log in %s\n' "$mode" "$session"
    (
        if [[ $mode == flat ]]; then
            args+=(-novr-flat)
            export NOVR_BENCHMARK=0 NOVR_DESKTOP_MIRROR=0 NOVR_LINUX_FOVEATION=0 NOVR_LINUX_VRS=0 NOVR_LINUX_SINGLE_PASS=0
            export NOVR_PHYSICAL_HUD=0 NOVR_HALF_SCREENS=0 NOVR_SHARED_SHADOWS=0 NOVR_LIGHTER_CLOUDS=0
        elif grep -Eiq '"VALVE_runtime_is_steamvr"[[:space:]]*:[[:space:]]*true|"name"[[:space:]]*:[[:space:]]*"SteamVR"|vrclient\.so"' "$runtime"; then
            source "$PWD/NuclearOption_Data/Plugins/x86_64/NOVR-Timeline/enable.sh" || exit 1
        fi
        exec ./run_bepinex.sh ./NuclearOption.x86_64 -force-vulkan \
            -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 \
            -logFile "$session/Player.log" "${args[@]}"
    )
    [[ -f $session/request && ! -L $session/request ]] || exit 0
    next=$(<"$session/request")
    case "$mode/$next" in
        vr/flat|flat/vr) mode="$next" ;;
        *) printf 'Unexpected restart request. Please relaunch manually.\n' >&2; exit 1 ;;
    esac
done
LAUNCHER
chmod u+x "$copy"/{run-native.sh,run_bepinex.sh,NuclearOption.x86_64}
mv -nT -- "$copy" "$dest"
[[ ! -e $copy ]] || fail "Destination appeared during staging. Nothing overwritten."
printf 'Staged a separate preview. Start Steam and SteamVR, then run %q\n' "$dest/run-native.sh"
