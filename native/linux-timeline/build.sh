#!/usr/bin/env bash
# Requires Vulkan headers only. No system layer registration.
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
"${CC:-cc}" -O2 -std=c11 -fPIC -shared -pthread -Wall -Wextra -Werror -Wl,-z,defs,-z,relro,-z,now \
    timeline.c -o "${1:-libNOVRTimeline.so}"
