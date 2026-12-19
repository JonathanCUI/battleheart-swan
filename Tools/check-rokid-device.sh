#!/usr/bin/env bash
# Read-only Station Pro preflight. No install, launch, permission or settings changes.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
version=$(awk '/^m_EditorVersion:/{print $2; exit}' "$root/ProjectSettings/ProjectVersion.txt")
adb=${ADB:-adb}
if ! command -v "$adb" >/dev/null && [[ -z ${ADB:-} ]]; then
    for sdk in "${ANDROID_HOME:-}" "${ANDROID_SDK_ROOT:-}" \
        "/Applications/Unity/Hub/Editor/$version/PlaybackEngines/AndroidPlayer/SDK" \
        "$HOME/Library/Android/sdk" "$HOME/Android/Sdk"; do
        if [[ -n $sdk && -x "$sdk/platform-tools/adb" ]]; then
            adb="$sdk/platform-tools/adb"
            break
        fi
    done
fi
if ! command -v "$adb" >/dev/null; then
    echo "未找到 adb。请将 ADB 环境变量指向 Android SDK 的 platform-tools/adb。" >&2
    exit 2
fi
if (( $# > 1 )); then
    echo "用法: $0 [设备序列号]" >&2
    exit 2
fi
serial=${1:-${ANDROID_SERIAL:-}}
if [[ -z $serial ]]; then
    devices=$("$adb" devices | awk 'NR>1 && NF>=2 {print $1}')
    if [[ -z $devices || $devices == *$'\n'* ]]; then
        echo "请连接一台 Station Pro，或通过 adb devices 查看并指定序列号。" >&2
        exit 2
    fi
    serial=$devices
fi
if [[ $("$adb" -s "$serial" get-state) != device ]]; then
    echo "设备未就绪。请检查 USB 连接和调试授权。" >&2
    exit 2
fi
read_device() {
    "$adb" -s "$serial" shell "$@" | tr -d '\r'
}
brand=$(read_device getprop ro.product.manufacturer)
model=$(read_device getprop ro.product.model)
api=$(read_device getprop ro.build.version.sdk)
abi=$(read_device getprop ro.product.cpu.abilist)
runtime=$(read_device pm list packages -e com.rokid.openxr.runtime)
printf '设备 %s %s\nAndroid API %s\nABI %s\n' "$brand" "$model" "$api" "$abi"
result=0
if [[ ! $api =~ ^[0-9]+$ ]] || (( api < 29 )) || [[ ,$abi, != *,arm64-v8a,* ]]; then
    echo "测试包要求 Android API 29 或更高版本以及 arm64-v8a。"
    result=1
fi
if ! grep -Fxq 'package:com.rokid.openxr.runtime' <<<"$runtime"; then
    echo "未检测到已启用的 com.rokid.openxr.runtime。请核对 Station Pro 和系统固件。"
    result=1
fi
if (( result == 0 )); then
    echo "系统版本、架构和运行时包检查通过。仍需戴上 Max Pro 验证显示和跟踪。"
fi
exit "$result"
