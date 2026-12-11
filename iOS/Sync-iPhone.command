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

snapshot() {
  [[ -f "$db" ]] || { print -u2 "请先运行 Mac 版 Quota Rings，等待第一次读数。"; return 1; }
  /usr/bin/sqlite3 -readonly -json -cmd '.timeout 2000' "$db" \
    'SELECT source,stamp,snapshot FROM latest ORDER BY source;' |
    /usr/bin/osascript -l JavaScript "$companion/Snapshot.js"
}

export_snapshot() {
  local json
  [[ -d "$cloud" ]] || { print -u2 "请先在 iPhone 上打开 Scriptable 并启用 iCloud Drive。"; return 1; }
  json=$(snapshot)
  [[ "$json" == '{"version":1,"rings":['* ]] || return 1
  local stage
  stage=$(mktemp "$cloud/.QuotaRings.XXXXXXXX")
  print -r -- "$json" > "$stage"
  mv -f "$stage" "$cloud/QuotaRings.json"
}

case "${1:-}" in
  --preview) snapshot; exit 0 ;;
  --export)
    if [[ -f "$agent" ]]; then export_snapshot; fi
    exit 0 ;;
esac

print "Quota Rings · iPhone 小组件"
print "1  开启同步。将组件脚本和四个圆环的图标类型、数值、读数时间及重置时间写入本人的 iCloud Drive。"
print "   登录本机期间每 5 分钟导出一次。只需在 iPhone 上选择相应的 Scriptable 小组件。"
print "2  停止同步。保留 iCloud 中的脚本与最后一次快照。"
print "其他输入退出。"
read -r "choice?请选择 1 或 2：" || exit 0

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
[[ "$choice" == 1 ]] || exit 0
[[ -d "$cloud" ]] || { print "未找到 Scriptable 的 iCloud 文件夹。请先在 iPhone 上打开 Scriptable，启用 iCloud 并新建一个脚本。"; exit 1; }
[[ -f "$companion/QuotaRings.js" && -f "$companion/Snapshot.js" ]] || { print "请完整解压下载的文件夹。"; exit 1; }
if [[ -e "$cloud/QuotaRings.js" ]] &&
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
if ! cmp -s "$companion/QuotaRings.js" "$cloud/QuotaRings.js"; then
  stage=$(mktemp "$cloud/.QuotaRingsScript.XXXXXXXX")
  cp "$companion/QuotaRings.js" "$stage"
  mv -f "$stage" "$cloud/QuotaRings.js"
fi
cp "$companion/QuotaRings.js" "$worker/installed.js"
export_snapshot
stop_agent
/usr/bin/plutil -create xml1 "$agent"
/usr/bin/plutil -insert Label -string "$label" "$agent"
/usr/bin/plutil -insert ProgramArguments -json '[]' "$agent"
/usr/bin/plutil -insert ProgramArguments.0 -string /bin/zsh "$agent"
/usr/bin/plutil -insert ProgramArguments.1 -string "$worker/Sync-iPhone.command" "$agent"
/usr/bin/plutil -insert ProgramArguments.2 -string --export "$agent"
/usr/bin/plutil -insert StartInterval -integer 300 "$agent"
/bin/launchctl bootstrap "$domain" "$agent"
print "已开启。请在 iPhone 主屏幕添加中号 Scriptable 小组件，编辑小组件并选择 QuotaRings。"
