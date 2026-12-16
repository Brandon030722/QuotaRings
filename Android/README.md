# Android 桌面四环 · 1.6.12

[下载签名 APK](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk) · [下载 Mac 版](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip) · [Windows 一键安装](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe) · [证书指纹](signing-cert.sha256) · [返回项目](../README.md)

在 Android 9 或更高版本的手机上查看 Mac 或 Windows 的四环读数。无需 Google 账号或 Google Play 服务。手机和电脑可以使用不同的网络，已有 iPhone 配对也可以同时使用。

<p align="center"><img src="images/widget.png" width="428" alt="Android 四环，使用模拟读数"></p>

这是 Android 15 模拟器用演示数据渲染的桌面小组件。背景使用半透明渐变和边缘高光。实际尺寸取决于桌面启动器。

## 1. 安装应用

用手机浏览器点击上方「下载签名 APK」。也可以右键电脑上的四环，Mac 选 **连接手机…**，Windows 选 **连接手机同步…**，进入 **Android → 显示下载码**，用系统相机或扫码工具打开下载链接。

![Mac 引导窗口的 Android 页与公开下载码](images/mac-android.png)

下载后打开 `QuotaRings-Android.apk`。如果 Android 要求确认安装来源，请核对 GitHub 的项目和文件名，再按系统提示完成安装。已安装的用户可用同一签名的 1.6.12 APK 覆盖升级，保留原配对和桌面小组件。请勿先卸载。

## 2. 用应用里的相机配对

1. 先让电脑四环显示至少一项读数。若仍在显示下载码，Mac 点「已安装，下一步」，Windows 点「收起下载码」。
2. 在电脑上点 **生成配对码**。已经连过 iPhone 时，直接点 **显示配对码**，可沿用原频道。
3. 手机打开 **Quota Rings → 扫描配对码**，允许本次使用相机，对准电脑上的私密二维码，点「连接」。首次配对码有效期为 5 分钟，请保持两端窗口打开直到收到快照。
4. 看到四环后即可关闭电脑上的引导。也可以在电脑上点「复制配对链接」，安全地传给自己的手机，选「粘贴配对链接」完成操作。

旧版 Mac 1.5.x 可从「连接 iPhone…」显示同一配对码，安卓应用可以直接识别其中的 Scriptable 链接。配对码和链接都含解密密钥，请勿截图分享。

<p align="center">
  <img src="images/connect.png" alt="等待连接的安卓应用，可选择扫码或粘贴" width="275">
  <img src="images/connected.png" alt="连接后可查看四环、刷新及添加到桌面" width="275">
</p>

上图为 Android 15 模拟器的连接前后界面，使用合成读数。相机取景与实际桌面固定操作会随设备和启动器变化。

## 3. 添加到桌面

手机点 **添加到桌面**，在系统弹窗里确认。如果启动器未提供快捷添加入口，请长按桌面空白处，打开「小组件」或「桌面插件」，找到 **Quota Rings**，将四环拖到桌面。推荐预留 4 × 2 格。轻触已添加的四环可回到应用查看读数时间，点「立即刷新」获取最新快照。

## 刷新与隐私

- **时间**。桌面应用每 5 分钟检查一次，变化时加密发送，重复读数通常每 10 分钟补发，中转余量不足时降频。安卓应用回到前台会自动检查，前台每 5 分钟刷新。放置四环后，系统每 5 分钟收到一次非唤醒刷新请求，另有 15 分钟周期任务兜底。系统可能合并或延后这些任务。移除最后一个组件后会停止组件计时。需要最新读数时，先在电脑的手机同步窗口中点「立即同步」，再在安卓应用点「立即刷新」。
- **数据**。手机只接收图标类别、比例、余额和币种、读数及重置时间。API 密钥、聊天记录、模型明细和每日 AI 账单留在电脑。ntfy.sh 可以看到网络地址、时间、消息大小和随机频道名。相机画面仅在本机解码。
- **离线**。配对信息和最近快照由 Android Keystore 中的 AES 密钥加密保护。无法获得有效新数据时显示缓存，过期额度会标为「待更新」。
- **解绑**。在手机点「断开这台手机」清除本机配对和缓存。若要使所有旧设备失去后续读取能力，在电脑上选择「停止同步」，然后重新配对需要保留的设备。

## 常见问题

| 现象 | 处理方法 |
| --- | --- |
| 扫码打开下载页 | 这是公开下载码。在电脑上点「生成配对码」，用 Quota Rings 内置扫描器识别。 |
| 手机跳转到 Scriptable | 从安卓应用点「扫描配对码」，或使用「粘贴配对链接」。 |
| 一直显示离线缓存 | 检查双方能否访问 ntfy.sh，再核对电脑的上次同步时间。首次确认已超时可重新生成配对码。 |
| 找不到组件 | 先打开一次应用，回到桌面长按空白处，检查启动器是否支持 Android 小组件。 |

## 源码构建与签名

准备 JDK 17、Android SDK Platform 35、Build Tools 35.0.0、Python 3、curl 和 zip。设置 `JAVA_HOME`、`ANDROID_HOME` 后在仓库根目录运行以下命令。构建脚本下载 ZXing Core 3.5.3 并核对 SHA-256。

```sh
bash Android/build.sh debug      # 生成仅供本次测试使用的签名 APK
bash Android/build.sh unsigned   # 生成待发布签名的 APK
bash Android/build.sh test       # 需要 Node.js，生成含离线演示数据的专用测试包
```

产物位于 `.build/android/`。发布者使用自己的密钥与 Android SDK 的 `apksigner` 签名。本项目的 Mac 发布工具为 `Tools/SignAndroid.swift`，使用登录钥匙串保存发布身份，并核对仓库中的证书指纹。测试包使用单独的临时证书。只有测试包编入测试入口及合成数据。模拟器脚本 `Android/tests/device.sh` 会卸载测试应用、重装调试包，应在专用模拟器中执行。

[APK 签名验证工具](https://developer.android.com/tools/apksigner) · [Android 小组件](https://developer.android.com/develop/ui/views/appwidgets/overview) · [ZXing 许可](assets/ZXing-LICENSE.txt)
