import { common } from '@kit.AbilityKit';
import { BusinessError } from '@kit.BasicServicesKit';
import { scanBarcode, scanCore } from '@kit.ScanKit';
import { RingsCardView } from '../components/RingsCardView';
import {
  buildCardViewData,
  CardRingItem,
  CardViewData,
  ParsedLink,
  parsePairingLink,
  StoredRecord
} from '../core/Protocol';
import {
  disconnectPairing,
  loadCurrentState,
  SYNC_COALESCE_MS,
  SYNC_INTERVAL_MS,
  syncWithRelay
} from '../core/SyncService';

const ACCENT_GREEN = '#63E594';
const TEXT_MUTED = '#ACB9BE';
const DANGER_RED = '#FF746B';

@CustomDialog
struct PasteLinkDialog {
  controller: CustomDialogController;
  @State value: string = '';
  onSubmit: (linkText: string) => void = (_text: string) => {};

  build() {
    Column({ space: 14 }) {
      Text('粘贴配对链接')
        .fontSize(18)
        .fontWeight(FontWeight.Bold)
        .fontColor('#FFFFFF')
        .width('100%')

      Text('请在电脑端 Quota Rings 的「连接手机…」弹窗中点击「复制配对链接」，再粘贴到此处。')
        .fontSize(13)
        .fontColor(TEXT_MUTED)
        .lineHeight(19)
        .width('100%')

      TextInput({ placeholder: '粘贴私密配对链接', text: this.value })
        .type(InputType.Password)
        .backgroundColor('#1AFFFFFF')
        .fontColor('#FFFFFF')
        .placeholderColor('#70FFFFFF')
        .borderRadius(12)
        .height(44)
        .padding({ left: 12, right: 12 })
        .onChange((val: string) => {
          this.value = val;
        })

      Row({ space: 12 }) {
        Button('取消')
          .layoutWeight(1)
          .height(42)
          .fontSize(15)
          .fontColor('#FFFFFF')
          .backgroundColor('#18FFFFFF')
          .borderRadius(12)
          .onClick(() => {
            this.controller.close();
          })

        Button('继续')
          .layoutWeight(1)
          .height(42)
          .fontSize(15)
          .fontWeight(FontWeight.Medium)
          .fontColor('#092614')
          .backgroundColor(ACCENT_GREEN)
          .borderRadius(12)
          .onClick(() => {
            const text = this.value;
            this.controller.close();
            this.onSubmit(text);
          })
      }
      .width('100%')
    }
    .padding(22)
    .borderRadius(20)
    .border({ width: 1, color: '#30FFFFFF' })
    .backgroundColor('#182125')
  }
}

@CustomDialog
struct ConfirmActionDialog {
  controller: CustomDialogController;
  title: string = '';
  message: string = '';
  confirmText: string = '确认';
  destructive: boolean = false;
  onConfirm: () => void = () => {};

  build() {
    Column({ space: 14 }) {
      Text(this.title)
        .fontSize(18)
        .fontWeight(FontWeight.Bold)
        .fontColor('#FFFFFF')
        .width('100%')

      Text(this.message)
        .fontSize(13.5)
        .fontColor(TEXT_MUTED)
        .lineHeight(20)
        .width('100%')

      Row({ space: 12 }) {
        Button('取消')
          .layoutWeight(1)
          .height(42)
          .fontSize(15)
          .fontColor('#FFFFFF')
          .backgroundColor('#18FFFFFF')
          .borderRadius(12)
          .onClick(() => {
            this.controller.close();
          })

        Button(this.confirmText)
          .layoutWeight(1)
          .height(42)
          .fontSize(15)
          .fontWeight(FontWeight.Medium)
          .fontColor(this.destructive ? '#FFFFFF' : '#092614')
          .backgroundColor(this.destructive ? '#D9433C' : ACCENT_GREEN)
          .borderRadius(12)
          .onClick(() => {
            this.controller.close();
            this.onConfirm();
          })
      }
      .width('100%')
    }
    .padding(22)
    .borderRadius(20)
    .border({ width: 1, color: '#30FFFFFF' })
    .backgroundColor('#182125')
  }
}

@Entry
@Component
struct Index {
  @StorageProp('topInsetVp') topInsetVp: number = 36;
  @StorageProp('bottomInsetVp') bottomInsetVp: number = 24;

  @State busy: boolean = true;
  @State linked: boolean = false;
  @State statusMessage: string = '';
  @State statusError: boolean = false;
  @State cardData: CardViewData = buildCardViewData(null, Math.floor(Date.now() / 1000));
  @State showWidgetGuide: boolean = false;

  private pendingLink: ParsedLink | null = null;
  private pageVisible: boolean = false;
  private timerId: number = -1;

  private pasteController: CustomDialogController | null = null;
  private confirmPairController: CustomDialogController | null = null;
  private confirmDisconnectController: CustomDialogController | null = null;

  private hostContext(): common.UIAbilityContext {
    return this.getUIContext().getHostContext() as common.UIAbilityContext;
  }

  aboutToAppear(): void {
    this.loadInitialState();
  }

  onPageShow(): void {
    this.pageVisible = true;
    this.startAutoRefresh();
    if (this.linked && !this.busy) {
      this.performRefresh(null, true);
    }
  }

  onPageHide(): void {
    this.pageVisible = false;
    this.stopAutoRefresh();
  }

  aboutToDisappear(): void {
    this.stopAutoRefresh();
  }

  private startAutoRefresh(): void {
    this.stopAutoRefresh();
    this.timerId = setInterval(() => {
      if (this.pageVisible && this.linked && !this.busy) {
        this.performRefresh(null, true);
      }
    }, SYNC_INTERVAL_MS);
  }

  private stopAutoRefresh(): void {
    if (this.timerId >= 0) {
      clearInterval(this.timerId);
      this.timerId = -1;
    }
  }

  private async loadInitialState(): Promise<void> {
    this.busy = true;
    try {
      const record = await loadCurrentState(this.hostContext());
      this.applyRecord(record, '', false);
      if (this.pageVisible) {
        await this.performRefresh(null, true);
      }
    } catch (_err) {
      this.applyRecord(null, '无法读取安全存储，请重新配对。', true);
    }
  }

  private applyRecord(record: StoredRecord | null, message: string, isError: boolean): void {
    this.busy = false;
    this.linked = record !== null;
    this.cardData = buildCardViewData(record, Math.floor(Date.now() / 1000));
    this.statusError = isError;
    if (message.length > 0) {
      this.statusMessage = message;
    } else if (record !== null) {
      this.statusMessage = record.offline ? '离线缓存' : '已连接电脑';
    } else {
      this.statusMessage = '等待连接';
    }
  }

  private async performRefresh(incoming: ParsedLink | null, automatic: boolean): Promise<void> {
    if (this.busy) {
      if (!automatic && this.linked) {
        this.statusMessage = '正在刷新…';
        this.statusError = false;
      }
      return;
    }

    this.busy = true;
    if (!automatic) {
      this.statusError = false;
      this.statusMessage = incoming !== null ? '正在连接，请保持电脑配对窗口打开…' : '正在刷新…';
    }

    const result = await syncWithRelay(
      this.hostContext(),
      incoming,
      automatic ? SYNC_COALESCE_MS : 0
    );
    this.applyRecord(result.record, result.message, !result.ok && result.message.length > 0);
  }

  private async startScan(): Promise<void> {
    if (this.busy) {
      return;
    }
    const options: scanBarcode.ScanOptions = {
      scanTypes: [scanCore.ScanType.QR_CODE],
      enableMultiMode: false,
      enableAlbum: true
    };
    try {
      const res: scanBarcode.ScanResult = await scanBarcode.startScanForResult(this.hostContext(), options);
      this.promptConfirmPairing(res.originalValue);
    } catch (err) {
      const biz = err as BusinessError;
      if (biz.code === 1000500002) {
        return;
      }
      this.statusError = true;
      this.statusMessage = '相机暂不可用，请改用「粘贴配对链接」。';
    }
  }

  private openPasteDialog(): void {
    if (this.busy) {
      return;
    }
    this.pasteController = new CustomDialogController({
      builder: PasteLinkDialog({
        onSubmit: (rawText: string) => {
          this.promptConfirmPairing(rawText);
        }
      }),
      autoCancel: true,
      customStyle: true
    });
    this.pasteController.open();
  }

  private promptConfirmPairing(rawLink: string): void {
    try {
      this.pendingLink = parsePairingLink(rawLink);
    } catch (_err) {
      this.statusError = true;
      this.statusMessage = '无法识别配对码，请重新扫码或粘贴完整链接。';
      return;
    }

    this.confirmPairController = new CustomDialogController({
      builder: ConfirmActionDialog({
        title: '连接这台电脑？',
        message: '确认后将通过 ntfy.sh 接收端到端加密的四环读数。中转服务仅可见网络地址、发送时间和随机频道名。',
        confirmText: '连接',
        destructive: false,
        onConfirm: () => {
          const target = this.pendingLink;
          this.pendingLink = null;
          if (target !== null) {
            this.performRefresh(target, false);
          }
        }
      }),
      autoCancel: true,
      customStyle: true
    });
    this.confirmPairController.open();
  }

  private promptDisconnect(): void {
    if (this.busy) {
      return;
    }
    this.confirmDisconnectController = new CustomDialogController({
      builder: ConfirmActionDialog({
        title: '断开连接？',
        message: '将清除这台手机的配对密钥和本机读数，同一频道下的其他设备可继续使用。',
        confirmText: '断开',
        destructive: true,
        onConfirm: async () => {
          this.busy = true;
          this.statusError = false;
          this.statusMessage = '正在清除…';
          try {
            const result = await disconnectPairing(this.hostContext());
            this.applyRecord(result.record, result.message, !result.ok);
          } catch (_err) {
            this.busy = false;
            this.statusError = true;
            this.statusMessage = '未能完成清理，请重试';
          }
        }
      }),
      autoCancel: true,
      customStyle: true
    });
    this.confirmDisconnectController.open();
  }

  build() {
    Scroll() {
      Column({ space: 18 }) {
        // 顶部品牌标题
        Row({ space: 12 }) {
          Image($r('app.media.app_logo'))
            .width(42)
            .height(42)
            .borderRadius(10)
            .objectFit(ImageFit.Contain)

          Column({ space: 2 }) {
            Text('Quota Rings')
              .fontSize(24)
              .fontWeight(FontWeight.Bold)
              .fontColor('#FFFFFF')
            Text('HarmonyOS NEXT 原生版')
              .fontSize(12)
              .fontColor(TEXT_MUTED)
          }
          .alignItems(HorizontalAlign.Start)
        }
        .width('100%')
        .padding({ top: 6 })

        // 四环预览卡片
        RingsCardView({
          cardData: this.cardData,
          onRefreshClick: () => {
            if (this.linked && !this.busy) {
              this.performRefresh(null, false);
            }
          }
        })

        // 状态提示条
        Row({ space: 8 }) {
          if (this.busy) {
            LoadingProgress()
              .width(16)
              .height(16)
              .color(ACCENT_GREEN)
          }
          Text(this.statusMessage)
            .fontSize(13.5)
            .fontColor(this.statusError ? '#FFAE52' : ACCENT_GREEN)
            .lineHeight(19)
            .layoutWeight(1)
        }
        .width('100%')
        .padding({ left: 4, right: 4 })

        if (this.linked) {
          Button('立即刷新')
            .width('100%')
            .height(48)
            .fontSize(16)
            .fontWeight(FontWeight.Medium)
            .fontColor('#092614')
            .backgroundColor(ACCENT_GREEN)
            .borderRadius(16)
            .enabled(!this.busy)
            .opacity(this.busy ? 0.6 : 1.0)
            .onClick(() => {
              this.performRefresh(null, false);
            })

          Button(this.showWidgetGuide ? '收起桌面卡片指引' : '添加到桌面（2×4 服务卡片）')
            .width('100%')
            .height(48)
            .fontSize(15.5)
            .fontColor('#FFFFFF')
            .backgroundColor('#16FFFFFF')
            .border({ width: 1, color: '#26FFFFFF' })
            .borderRadius(16)
            .onClick(() => {
              this.showWidgetGuide = !this.showWidgetGuide;
            })

          if (this.showWidgetGuide) {
            Column({ space: 6 }) {
              Text('添加桌面卡片步骤')
                .fontSize(14)
                .fontWeight(FontWeight.Medium)
                .fontColor('#FFFFFF')
              Text('1. 返回手机桌面，双指捏合或长按桌面空白处，选择「服务卡片」。')
                .fontSize(13)
                .fontColor(TEXT_MUTED)
                .lineHeight(19)
              Text('2. 找到「Quota Rings」，添加「2×4 四环额度」卡片到桌面。')
                .fontSize(13)
                .fontColor(TEXT_MUTED)
                .lineHeight(19)
              Text('3. 鸿蒙系统限制定时自动刷新最小间隔为 30 分钟；需要立刻查看最新额度时，轻触卡片底部状态条即可原地刷新，无需打开应用。')
                .fontSize(13)
                .fontColor(TEXT_MUTED)
                .lineHeight(19)
            }
            .width('100%')
            .alignItems(HorizontalAlign.Start)
            .padding(16)
            .borderRadius(16)
            .backgroundColor('#10FFFFFF')
            .border({ width: 1, color: '#20FFFFFF' })
          }

          // 四环逐项读数明细
          Column({ space: 12 }) {
            Text('四环读数明细')
              .fontSize(17)
              .fontWeight(FontWeight.Medium)
              .fontColor('#FFFFFF')
              .width('100%')

            ForEach(this.cardData.rings, (ring: CardRingItem, index: number) => {
              Row() {
                Column({ space: 2 }) {
                  Text(ring.sourceLabel)
                    .fontSize(14.5)
                    .fontWeight(FontWeight.Medium)
                    .fontColor('#FFFFFF')
                  Text(ring.resetText.length > 0 ? ring.timeText + ' · ' + ring.resetText : ring.timeText)
                    .fontSize(12)
                    .fontColor(TEXT_MUTED)
                }
                .alignItems(HorizontalAlign.Start)
                .layoutWeight(1)

                Text(ring.valueText)
                  .fontSize(15)
                  .fontWeight(FontWeight.Medium)
                  .fontColor(ring.hasReading ? ring.color : TEXT_MUTED)
              }
              .width('100%')
              .padding({ top: 4, bottom: 4 })
            }, (ring: CardRingItem, index: number) =>
              `${index}_${ring.icon}_${ring.valueText}_${ring.timeText}_${ring.resetText}_${ring.color}_${ring.hasReading}`)
          }
          .width('100%')
          .padding(16)
          .borderRadius(18)
          .backgroundColor('#10FFFFFF')
          .border({ width: 1, color: '#1EFFFFFF' })

          Text('电脑端每 5 分钟检查一次并在变化时加密发送；应用在前台时每 5 分钟自动拉取，桌面卡片支持系统 30 分钟周期保底与轻触底部即时刷新。')
            .fontSize(12.5)
            .fontColor(TEXT_MUTED)
            .lineHeight(18)
            .width('100%')

          Button('断开这台手机')
            .width('100%')
            .height(46)
            .fontSize(15)
            .fontColor(DANGER_RED)
            .backgroundColor('#18FF534B')
            .border({ width: 1, color: '#38FF534B' })
            .borderRadius(16)
            .enabled(!this.busy)
            .onClick(() => {
              this.promptDisconnect();
            })
        } else {
          Column({ space: 8 }) {
            Text('连接你的电脑')
              .fontSize(20)
              .fontWeight(FontWeight.Bold)
              .fontColor('#FFFFFF')
            Text('在 macOS 或 Windows 桌面右键 Quota Rings 四环，选择「连接手机…」，点击「生成配对码」后扫描二维码即可接入。')
              .fontSize(14)
              .fontColor(TEXT_MUTED)
              .lineHeight(21)
          }
          .width('100%')
          .alignItems(HorizontalAlign.Start)
          .padding({ top: 6 })

          Button('扫描配对码')
            .width('100%')
            .height(50)
            .fontSize(16)
            .fontWeight(FontWeight.Medium)
            .fontColor('#092614')
            .backgroundColor(ACCENT_GREEN)
            .borderRadius(16)
            .enabled(!this.busy)
            .onClick(() => {
              this.startScan();
            })

          Button('粘贴配对链接')
            .width('100%')
            .height(48)
            .fontSize(15.5)
            .fontColor('#FFFFFF')
            .backgroundColor('#16FFFFFF')
            .border({ width: 1, color: '#26FFFFFF' })
            .borderRadius(16)
            .enabled(!this.busy)
            .onClick(() => {
              this.openPasteDialog();
            })

          Text('配对密钥保存在鸿蒙系统关键资产安全库（Asset Store），二维码仅在本机识别，所有四环读数经 ChaCha20-Poly1305 端到端加密传输。')
            .fontSize(12.5)
            .fontColor(TEXT_MUTED)
            .lineHeight(18)
            .width('100%')
            .padding({ top: 4 })
        }
      }
      .width('100%')
      .padding({
        left: 20,
        right: 20,
        top: this.topInsetVp + 12,
        bottom: this.bottomInsetVp + 24
      })
    }
    .width('100%')
    .height('100%')
    .scrollBar(BarState.Off)
    .edgeEffect(EdgeEffect.Spring)
    .linearGradient({
      angle: 145,
      colors: [
        ['#17312B', 0.0],
        ['#121A1E', 0.52],
        ['#0E1216', 1.0]
      ]
    })
  }
}
