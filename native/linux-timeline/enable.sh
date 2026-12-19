#!/usr/bin/env bash
# Source in the SteamVR player subshell so other launches keep their own layers.
novr_enable_timeline_layer() {
    local dir layer=VK_LAYER_NOVR_steamvr_timeline
    dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P) || return 1
    if [[ "$dir" == *:* || ! -s "$dir/novr-timeline.json" || ! -s "$dir/libNOVRTimeline.so" ]]; then
        printf 'NOVR: The local SteamVR Vulkan layer is missing or its directory is invalid.\n' >&2
        return 1
    fi
    # An explicit VK_LAYER_PATH takes precedence over VK_ADD_LAYER_PATH.
    if [[ -n "${VK_LAYER_PATH:-}" ]]; then
        if [[ ":${VK_LAYER_PATH}:" != *":$dir:"* ]]; then
            export VK_LAYER_PATH="$dir:$VK_LAYER_PATH"
        fi
    elif [[ ":${VK_ADD_LAYER_PATH:-}:" != *":$dir:"* ]]; then
        export VK_ADD_LAYER_PATH="$dir${VK_ADD_LAYER_PATH:+:$VK_ADD_LAYER_PATH}"
    fi
    if [[ ":${VK_INSTANCE_LAYERS:-}:" != *":$layer:"* ]]; then
        export VK_INSTANCE_LAYERS="$layer${VK_INSTANCE_LAYERS:+:$VK_INSTANCE_LAYERS}"
    fi
}
novr_enable_timeline_layer || { unset -f novr_enable_timeline_layer; return 1; }
unset -f novr_enable_timeline_layer
