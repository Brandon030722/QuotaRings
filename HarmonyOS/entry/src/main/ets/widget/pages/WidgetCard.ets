const cardStorage = new LocalStorage();

interface CardRingModel {
  icon: string;
  valueText: string;
  percent: number;
  color: string;
  stale: boolean;
  hasReading: boolean;
}

interface CardStateModel {
  linked: boolean;
  offline: boolean;
  statusText: string;
  rings: CardRingModel[];
}

interface RouterAction {
  action: string;
  abilityName: string;
}

interface RefreshParams {
  action: string;
}

interface MessageAction {
  action: string;
  params: RefreshParams;
}

function defaultCardState(): CardStateModel {
  return {
    linked: false,
    offline: false,
    statusText: '打开 Quota Rings 连接电脑',
    rings: [
      { icon: 'gateway', valueText: '—', percent: 0, color: '#40DE70', stale: true, hasReading: false },
      { icon: 'gateway', valueText: '—', percent: 0, color: '#40DE70', stale: true, hasReading: false },
      { icon: 'gateway', valueText: '—', percent: 0, color: '#40DE70', stale: true, hasReading: false },
      { icon: 'gateway', valueText: '—', percent: 0, color: '#40DE70', stale: true, hasReading: false }
    ]
  };
}

function iconResource(icon: string): Resource {
  switch (icon) {
    case 'codex':
      return $r('app.media.ic_codex');
    case 'gemini':
      return $r('app.media.ic_gemini');
    case 'partner':
    case 'claude':
      return $r('app.media.ic_claude');
    case 'deepseek':
      return $r('app.media.ic_deepseek');
    case 'openRouter':
      return $r('app.media.ic_openrouter');
    default:
      return $r('app.media.ic_gateway');
  }
}

@Entry(cardStorage)
@Component
struct WidgetCard {
  @LocalStorageProp('cardJson') @Watch('onCardJsonChanged') cardJson: string = '';
  @State card: CardStateModel = defaultCardState();

  aboutToAppear(): void {
    this.parseCardState();
  }

  onCardJsonChanged(): void {
    this.parseCardState();
  }

  private parseCardState(): void {
    if (this.cardJson.length === 0) {
      this.card = defaultCardState();
      return;
    }
    try {
      const parsed = JSON.parse(this.cardJson) as CardStateModel;
      if (parsed !== null && Array.isArray(parsed.rings) && parsed.rings.length === 4) {
        this.card = parsed;
      }
    } catch (_err) {
      this.card = defaultCardState();
    }
  }

  private openMainApp(): void {
    const payload: RouterAction = {
      action: 'router',
      abilityName: 'EntryAbility'
    };
    postCardAction(this, payload);
  }

  private refreshInPlace(): void {
    if (!this.card.linked) {
      this.openMainApp();
      return;
    }
    const params: RefreshParams = { action: 'refresh' };
    const payload: MessageAction = {
      action: 'message',
      params: params
    };
    postCardAction(this, payload);
  }

  build() {
    Column() {
      Row() {
        ForEach(this.card.rings, (ring: CardRingModel, index: number) => {
          Column({ space: 6 }) {
            Stack({ alignContent: Alignment.Center }) {
              Progress({
                value: ring.hasReading ? ring.percent : 0,
                total: 100,
                type: ProgressType.Ring
              })
                .width(50)
                .height(50)
                .color(ring.color)
                .backgroundColor('#30FFFFFF')
                .style({ strokeWidth: 4.8, enableSmoothEffect: false })
                .opacity(ring.stale ? 0.48 : 1.0)

              if (ring.hasReading) {
                Image(iconResource(ring.icon))
                  .width(21)
                  .height(21)
                  .objectFit(ImageFit.Contain)
                  .opacity(ring.stale ? 0.65 : 0.96)
              }
            }
            .width(50)
            .height(50)

            Text(ring.valueText)
              .fontSize(ring.valueText.length > 6 ? 11 : 13)
              .fontWeight(FontWeight.Medium)
              .fontColor(ring.hasReading ? (ring.stale ? '#A8FFFFFF' : '#F2FFFFFF') : '#7AFFFFFF')
              .maxLines(1)
              .textOverflow({ overflow: TextOverflow.Ellipsis })
          }
          .layoutWeight(1)
          .alignItems(HorizontalAlign.Center)
        }, (ring: CardRingModel, index: number) =>
          `${index}_${ring.icon}_${ring.valueText}_${Math.round(ring.percent)}_${ring.color}_${ring.stale}_${ring.hasReading}`)
      }
      .width('100%')
      .layoutWeight(1)
      .alignItems(VerticalAlign.Center)
      .onClick(() => {
        this.openMainApp();
      })

      Row({ space: 6 }) {
        Text(this.card.statusText)
          .fontSize(11)
          .fontColor('#B8FFFFFF')
          .maxLines(1)
          .textOverflow({ overflow: TextOverflow.Ellipsis })

        if (this.card.linked) {
          Image($r('app.media.ic_refresh'))
            .width(12)
            .height(12)
            .opacity(0.75)
        }
      }
      .width('100%')
      .height(24)
      .justifyContent(FlexAlign.Center)
      .alignItems(VerticalAlign.Center)
      .borderRadius(12)
      .backgroundColor('#12FFFFFF')
      .onClick(() => {
        this.refreshInPlace();
      })
    }
    .width('100%')
    .height('100%')
    .padding({ left: 12, right: 12, top: 12, bottom: 10 })
    .borderRadius(20)
    .border({ width: 1, color: '#38FFFFFF' })
    .linearGradient({
      angle: 142,
      colors: [
        ['#E8414C50', 0.0],
        ['#EE232B30', 0.55],
        ['#F4171D22', 1.0]
      ]
    })
  }
}
