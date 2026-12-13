# Quota Rings · 鸿蒙版

在鸿蒙手机桌面直接查看电脑端同步的四环额度与 API 余额，支持 macOS 和 Windows 桌面版扫码连接。

## 先确认你的鸿蒙版本

* **HarmonyOS 4.x 及以下（兼容安卓应用）**：无需使用本目录，请直接下载安装 [QuotaRings-Android.apk](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk)。
* **HarmonyOS NEXT / HarmonyOS 5+（纯血鸿蒙）**：请使用本目录下的原生 ArkTS 工程编译安装。

## 为什么暂不直接提供安装包下载？

HarmonyOS NEXT 强制要求应用签名与 Profile 授权机制，不允许像 Android 那样把未经过官方应用市场上架的包直接发送侧载安装；个人上架华为应用市场还需要软件著作权证明与工信部 APP 备案。因此仓库提供完整开源工程，供有真机的用户用 DevEco Studio 自动签名安装到自己的设备上使用。

## 编译与安装到真机

1. 安装 **DevEco Studio**（工程兼容 `API 20` / `HarmonyOS 6.0.0(20)+`）。
2. 用 DevEco Studio 打开仓库下的 `HarmonyOS/` 目录。
3. 使用数据线连接鸿蒙手机并开启「开发者选项 → USB 调试」。
4. 在 DevEco Studio 打开 **File → Project Structure → Signing Configs**，登录华为账号勾选 **Automatically generate signature**，自动生成调试证书与 Profile。
5. 点击右上角运行按钮（Run `entry`）安装到手机。

## 命令行构建未签名 HAP

```powershell
hvigorw.bat assembleHap --mode module -p module=entry@default -p product=default --no-daemon
```

产物位于 `HarmonyOS/entry/build/default/outputs/default/entry-default-unsigned.hap`。

## 连接电脑与添加桌面卡片

1. 在电脑端（macOS 或 Windows）右键 Quota Rings 四环，选择 **「连接手机…」** → **「生成配对码」**。
2. 在鸿蒙版 Quota Rings 点击 **「扫描配对码」**（或「粘贴配对链接」），确认连接后完成加密配对。
3. 返回桌面，双指捏合或长按桌面空白处，选择 **「服务卡片」**，找到 **Quota Rings** 并添加 **2×4 四环额度**卡片到桌面。

## 刷新机制与隐私说明

* **桌面卡片刷新限制**：HarmonyOS NEXT 系统规定 `form_config.json` 定时刷新最小步长为 **30 分钟**（每日有次数上限）。除了申请系统最快 5 分钟动态刷新外，**轻触卡片底部的同步状态栏即可原地立即拉取最新数据，无需跳转打开 App**；点击圆环主体区域可打开主应用查看详细重置时间。
* **端到端加密**：配对链接中的 32 字节密钥保存在系统 **Asset Store（关键资产存储服务）** 中，所有四环快照由电脑端使用 **ChaCha20-Poly1305** 加密，经 `ntfy.sh` 中转传输，鸿蒙端在本地校验签名并解密。
