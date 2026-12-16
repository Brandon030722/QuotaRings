// One-colour receipt stamps. The build inlines the same blossom as the desktop rings.
window.ReceiptMarks = (() => {
  const blossom = new Path2D('__BLOSSOM_PATH__')
  const star = new Path2D('M0 -14 C1.9 -5.25 5.25 -1.9 14 0 C5.25 1.9 1.9 5.25 0 14 C-1.9 5.25 -5.25 1.9 -14 0 C-5.25 -1.9 -1.9 -5.25 0 -14Z')
  const burst = new Path2D('M0 0 L1.95 -12.15 M0 0 L5.66 -9.2 M0 0 L10.67 -4.61 M0 0 L12.15 1.95 M0 0 L9.2 5.66 M0 0 L4.61 10.67 M0 0 L-1.95 12.15 M0 0 L-5.66 9.2 M0 0 L-10.67 4.61 M0 0 L-12.15 -1.95 M0 0 L-9.2 -5.66 M0 0 L-4.61 -10.67')
  const fork = new Path2D('M-12 0 H-6 C0 0 0 -8 6 -8 H12 M-6 0 C0 0 0 8 6 8 H12 M8 -12 L12 -8 8 -4 M8 4 L12 8 8 12')
  const gateway = new Path2D('M0 -8 L-9.3 8.05 9.3 8.05 Z')
  const nodes = new Path2D()
  for (const [x, y] of [[0, -8], [-9.3, 8.05], [9.3, 8.05]]) {
    nodes.moveTo(x + 3.8, y)
    nodes.arc(x, y, 3.8, 0, 2 * Math.PI)
  }
  const whale = new Path2D('M-14 -2 C-12 -8 -6 -10 0 -5 C4 -2 6 -1 8 -3 Q5 -6 7 -10 Q10 -10 11 -7 Q12 -8 14 -8 Q14 -4 11 -2 C10 1 10 4 6 6 L9 9 Q4 10 2 8 C-6 11 -13 5 -14 -2 Z M-10 -1 Q-6 5 1 4 Q-5 1 -7 -3 Q-9 -4 -10 -1Z M-10 -5 A1.2 1.2 0 1 0 -7.6 -5 A1.2 1.2 0 1 0 -10 -5')
  const arch = new Path2D('M-14 8 C-7 4 -7 -10 0 -10 C7 -10 7 4 14 8 Q14 11 10 10 C5 9 5 1 0 1 C-5 1 -5 9 -10 10 Q-14 11 -14 8Z')
  const arm = new Path2D('M-2 -13 H2 L10 0.85 L8 4.3 L0 -9.5 L-1.3 -7.25 H-5.3 Z M-8.25 -5.25 H1.1 L3.1 -1.75 H-10.25 Z')
  const dot = new Path2D()
  dot.arc(0, 0, 3.8, 0, Math.PI * 2)

  // Prefer the model when a router prefixes its name, e.g. openrouter/qwen3.
  function draw(ctx, name, x, y, size) {
    const id = String(name).toLowerCase()
    ctx.save()
    try {
      ctx.translate(x, y)
      if (/open[ _-]?ai|gpt|codex|(?:^|[^a-z0-9])o\d+(?![a-z0-9])/.test(id)) {
        ctx.scale(size / 358, size / 358)
        ctx.translate(-358, -358)
        ctx.fill(blossom)
        return
      }
      ctx.scale(size / 28, size / 28)
      ctx.strokeStyle = ctx.fillStyle
      ctx.lineWidth = 2.85
      ctx.lineCap = ctx.lineJoin = 'round'
      ctx.setLineDash([])
      if (/claude|anthropic|sonnet|opus|haiku/.test(id)) ctx.stroke(burst)
      else if (/gemini|双子座/.test(id)) ctx.fill(star)
      else if (/deep[ _-]?seek|深度求索/.test(id)) ctx.fill(whale, 'evenodd')
      else if (/qwen|千问/.test(id)) {
        for (let i = 0; i < 3; i++) {
          ctx.fill(arm)
          ctx.rotate(2 * Math.PI / 3)
        }
      } else if (/anti[ _-]?gravity/.test(id)) ctx.fill(arch)
      else if (/google/.test(id)) ctx.fill(star)
      else if (/open[ _-]?router/.test(id)) ctx.stroke(fork)
      else if (/gateway|网关/.test(id)) {
        ctx.stroke(gateway)
        ctx.fill(nodes)
      } else ctx.fill(dot)
    } finally {
      ctx.restore()
    }
  }
  return { draw }
})()
