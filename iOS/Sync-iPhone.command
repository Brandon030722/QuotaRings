#!/bin/zsh
set -euo pipefail
umask 077
companion="${0:A:h}"
support="$HOME/Library/Application Support/QuotaRings"
db="$support/History.sqlite3"
cloud="$HOME/Library/Mobile Documents/iCloud~dk~simonbs~Scriptable/Documents"
worker="$support/iPhone"
label=local.quota-rings.iphone
agent="$HOME/Library/LaunchAgents/$label.plist"
domain="gui/$(id -u)"
pairing=""

check_pairing() {
  local marker="$cloud/Pairing.txt"
  if [[ ! -d "$cloud" || -L "$cloud" || ! -f "$marker" || -L "$marker" ||
        "$pairing" != [0-9][0-9][0-9][0-9][0-9][0-9] || "$(<"$marker")" != "$pairing" ]]; then
    print -u2 "未匹配 iPhone。请在访达中下载共享文件夹，确认配对码后重试。"
    return 1
  fi
}

snapshot() {
  [[ -f "$db" ]] || { print -u2 "请先运行 Mac 版 Quota Rings，等待第一次读数。"; return 1; }
  /usr/bin/sqlite3 -readonly -json -cmd '.timeout 2000' "$db" \
    'SELECT source,stamp,snapshot FROM latest ORDER BY source;' |
    /usr/bin/osascript -l JavaScript "$companion/Snapshot.js"
}

export_snapshot() {
  local json
  json=$(snapshot)
  [[ "$json" == '{"version":1,"rings":['* ]] || return 1
  if [[ -n "$pairing" ]]; then check_pairing; fi
  [[ -d "$cloud" && ! -L "$cloud/QuotaRings.json" && ! -d "$cloud/QuotaRings.json" ]] ||
    { print -u2 "请检查同步文件夹和 QuotaRings.json。"; return 1; }
  local stage
  stage=$(mktemp "$cloud/.QuotaRings.XXXXXXXX")
  print -r -- "$json" > "$stage"
  mv -f "$stage" "$cloud/QuotaRings.json"
}

case "${1:-}" in
  --preview) snapshot; exit 0 ;;
  --export)
    [[ -f "$agent" ]] || exit 0
    if (( $# > 1 )); then
      [[ $# == 3 && -n "$3" ]] || exit 1
      cloud="$2"
      pairing="$3"
    fi
    export_snapshot
    exit 0 ;;
esac

print "Quota Rings · iPhone 小组件"
print "1  同一 iCloud 账户。同步组件脚本和四环读数。"
print "2  停止同步。保留 iCloud 中的脚本与最后一次快照。"
print "3  不同 iCloud 账户。只向 iPhone 共享的专用文件夹写入四环读数。"
print "   登录本机期间每 5 分钟更新图标类型、数值、币种、读数时间和重置时间。"
print "其他输入退出。"
read -r "choice?请选择 1、2 或 3：" || exit 0

stop_agent() {
  if /bin/launchctl print "$domain/$label" >/dev/null 2>&1; then
    /bin/launchctl bootout "$domain/$label"
  fi
  if [[ -f "$agent" && "$(/usr/bin/plutil -extract Label raw "$agent")" == "$label" ]]; then
    rm "$agent"
  fi
}

if [[ "$choice" == 2 ]]; then
  stop_agent
  print "已停止同步。"
  exit 0
fi
[[ "$choice" == 1 || "$choice" == 3 ]] || exit 0
[[ -f "$companion/QuotaRings.js" && -f "$companion/Snapshot.js" ]] || { print "请完整解压下载的文件夹。"; exit 1; }
if [[ "$choice" == 3 ]]; then
  print "请先把本包的 QuotaRings.js 放入手机的 Scriptable，运行后选择「跨账号同步四环」。"
  print "只将 QuotaRingsSync 文件夹共享给这台 Mac 的 Apple 账户，在 Mac 接受协作邀请。"
  read -r "pairing?输入手机上显示的六位配对码（回车取消）：" || exit 0
  [[ -n "$pairing" ]] || exit 0
  cloud=$(/usr/bin/osascript -e 'POSIX path of (choose folder with prompt "请选择 iPhone 共享给你的 QuotaRingsSync 文件夹")') || exit 0
  cloud="${cloud%/}"
  check_pairing
elif [[ ! -d "$cloud" ]]; then
  print "未找到 Scriptable 的 iCloud 文件夹。请先在 iPhone 上打开 Scriptable，启用 iCloud 并新建一个脚本。"
  exit 1
fi
if [[ "$choice" == 1 && -e "$cloud/QuotaRings.js" ]] &&
    ! cmp -s "$cloud/QuotaRings.js" "$companion/QuotaRings.js" &&
    ! cmp -s "$cloud/QuotaRings.js" "$worker/installed.js"; then
  print "iCloud 已有不同的 QuotaRings.js，请先在 Scriptable 中将它改名以保留原文件。"
  exit 1
fi
if [[ -e "$cloud/QuotaRings.json" ]] && ! /usr/bin/osascript -l JavaScript -e '
  ObjC.import("Foundation")
  function run(args) {
    const data = $.NSData.dataWithContentsOfFile(args[0])
    const obj = JSON.parse(ObjC.unwrap($.NSString.alloc.initWithDataEncoding(data, $.NSUTF8StringEncoding)))
    if (obj.version !== 1 || !Array.isArray(obj.rings) || obj.rings.length !== 4) throw Error("Unknown file")
  }' "$cloud/QuotaRings.json" 2>/dev/null; then
  print "iCloud 已有其他同名文件 QuotaRings.json，请先改名以保留原文件。"
  exit 1
fi
snapshot >/dev/null
mkdir -p "$worker" "$HOME/Library/LaunchAgents"
cp "$companion/Snapshot.js" "$worker/Snapshot.js"
cp "$companion/Sync-iPhone.command" "$worker/Sync-iPhone.command"
if [[ "$choice" == 1 ]]; then
  if ! cmp -s "$companion/QuotaRings.js" "$cloud/QuotaRings.js"; then
    stage=$(mktemp "$cloud/.QuotaRingsScript.XXXXXXXX")
    cp "$companion/QuotaRings.js" "$stage"
    mv -f "$stage" "$cloud/QuotaRings.js"
  fi
  cp "$companion/QuotaRings.js" "$worker/installed.js"
fi
export_snapshot
stop_agent
/usr/bin/plutil -create xml1 "$agent"
/usr/bin/plutil -insert Label -string "$label" "$agent"
/usr/bin/plutil -insert ProgramArguments -json '[]' "$agent"
/usr/bin/plutil -insert ProgramArguments.0 -string /bin/zsh "$agent"
/usr/bin/plutil -insert ProgramArguments.1 -string "$worker/Sync-iPhone.command" "$agent"
/usr/bin/plutil -insert ProgramArguments.2 -string --export "$agent"
if [[ "$choice" == 3 ]]; then
  /usr/bin/plutil -insert ProgramArguments.3 -string "$cloud" "$agent"
  /usr/bin/plutil -insert ProgramArguments.4 -string "$pairing" "$agent"
fi
/usr/bin/plutil -insert StartInterval -integer 300 "$agent"
/bin/launchctl bootstrap "$domain" "$agent"
print "已开启。请在 iPhone 主屏幕添加中号 Scriptable 小组件，编辑小组件并选择 QuotaRings。"
