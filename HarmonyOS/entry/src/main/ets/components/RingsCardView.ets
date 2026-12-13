import { CardRingItem, CardViewData } from '../core/Protocol';

export function cardIconResource(icon: string): Resource {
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

@Component
export struct RingsCardView {
  @Prop cardData: CardViewData = new CardViewData(false, false, '打开 Quota Rings 连接电脑', []);
  onRefreshClick?: () => void;

  build() {
    Column({ space: 12 }) {
      Row() {
        ForEach(this.cardData.rings, (ring: CardRingItem, index: number) => {
          Column({ space: 8 }) {
            Stack({ alignContent: Alignment.Center }) {
              Progress({
                value: ring.hasReading ? ring.percent : 0,
                total: 100,
                type: ProgressType.Ring
              })
                .width(56)
                .height(56)
                .color(ring.color)
                .backgroundColor('#30FFFFFF')
                .style({ strokeWidth: 5.5, enableSmoothEffect: true })
                .opacity(ring.stale ? 0.48 : 1.0)

              if (ring.hasReading) {
                Image(cardIconResource(ring.icon))
                  .width(23)
                  .height(23)
                  .objectFit(ImageFit.Contain)
                  .opacity(ring.stale ? 0.65 : 0.96)
              }
            }
            .width(56)
            .height(56)

            Text(ring.valueText)
              .fontSize(ring.valueText.length > 6 ? 12 : 14)
              .fontWeight(FontWeight.Medium)
              .fontColor(ring.hasReading ? (ring.stale ? '#A8FFFFFF' : '#F4FFFFFF') : '#7AFFFFFF')
              .maxLines(1)
              .textOverflow({ overflow: TextOverflow.Ellipsis })
          }
          .layoutWeight(1)
          .alignItems(HorizontalAlign.Center)
        }, (ring: CardRingItem, index: number) =>
          `${index}_${ring.icon}_${ring.valueText}_${Math.round(ring.percent)}_${ring.color}_${ring.stale}_${ring.hasReading}`)
      }
      .width('100%')
      .padding({ top: 6, bottom: 2 })

      Row({ space: 6 }) {
        Text(this.cardData.statusText)
          .fontSize(12)
          .fontColor('#CCFFFFFF')
          .maxLines(1)
          .textOverflow({ overflow: TextOverflow.Ellipsis })

        if (this.cardData.linked) {
          Image($r('app.media.ic_refresh'))
            .width(13)
            .height(13)
            .opacity(0.8)
        }
      }
      .width('100%')
      .height(28)
      .justifyContent(FlexAlign.Center)
      .alignItems(VerticalAlign.Center)
      .borderRadius(14)
      .backgroundColor('#14FFFFFF')
      .onClick(() => {
        if (this.onRefreshClick !== undefined) {
          this.onRefreshClick();
        }
      })
    }
    .width('100%')
    .padding({ left: 16, right: 16, top: 18, bottom: 14 })
    .borderRadius(24)
    .border({ width: 1, color: '#3CFFFFFF' })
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
