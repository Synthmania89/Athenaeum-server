import { useEffect, useRef } from 'react'

/**
 * Mono spectrum drawn above the progress bar: smooth curves (Catmull-Rom through many points),
 * a log frequency scale like a hi-fi analyser, colours spread around the theme's accent, a fade
 * towards the bottom and a glowing edge. It only animates while sound plays, then settles down.
 */

const F_MIN = 45, F_MAX = 12000

function parseColor(css: string, ctx: CanvasRenderingContext2D): [number, number, number] {
  ctx.fillStyle = '#000'
  ctx.fillStyle = css.trim() || '#e5a00d'
  const v = ctx.fillStyle as string
  if (v.startsWith('#')) return [parseInt(v.slice(1, 3), 16), parseInt(v.slice(3, 5), 16), parseInt(v.slice(5, 7), 16)]
  const m = v.match(/\d+(\.\d+)?/g)?.map(Number) ?? [229, 160, 13]
  return [m[0], m[1], m[2]]
}

function toHsl([r, g, b]: [number, number, number]): [number, number, number] {
  r /= 255; g /= 255; b /= 255
  const max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2
  if (max === min) return [0, 0, l * 100]
  const d = max - min
  const s = l > 0.5 ? d / (2 - max - min) : d / (max + min)
  const h = max === r ? (g - b) / d + (g < b ? 6 : 0) : max === g ? (b - r) / d + 2 : (r - g) / d + 4
  return [h * 60, s * 100, l * 100]
}

/** Five shades around the accent: cooler on the left (bass), warmer on the right. */
function palette(ctx: CanvasRenderingContext2D) {
  const accent = getComputedStyle(document.documentElement).getPropertyValue('--accent')
  const [h, s] = toHsl(parseColor(accent, ctx))
  const sat = Math.max(s, 55)
  // A grey theme still gets a gentle tint instead of flat grey.
  const spread = s < 12 ? 25 : 70
  return [-1, -0.5, 0, 0.5, 1].map((k, i) => `hsl(${(h + k * spread + 360) % 360} ${sat}% ${[52, 56, 60, 58, 54][i]}%)`)
}

export function Visualizer({ analyser, playing, className }: { analyser: AnalyserNode | null; playing: boolean; className?: string }) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const state = useRef({ levels: new Float32Array(0), raf: 0, colors: [] as string[], colorAt: 0, playing, wake: () => {} })
  state.current.playing = playing

  useEffect(() => {
    const el = canvas.current
    if (!el) return
    const ctx = el.getContext('2d')
    if (!ctx) return
    const st = state.current
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches
    let bins: Uint8Array<ArrayBuffer> | null = null

    const frame = (time: number) => {
      const dpr = Math.min(2, window.devicePixelRatio || 1)
      const w = el.clientWidth, h = el.clientHeight
      if (w === 0 || h === 0) { st.raf = requestAnimationFrame(frame); return }
      if (el.width !== Math.round(w * dpr) || el.height !== Math.round(h * dpr)) { el.width = Math.round(w * dpr); el.height = Math.round(h * dpr) }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
      ctx.clearRect(0, 0, w, h)
      if (time - st.colorAt > 1000 || st.colors.length === 0) { st.colors = palette(ctx); st.colorAt = time }

      // One point every ~6 px, enough for smooth curves without a polygon look.
      const n = Math.max(48, Math.min(220, Math.round(w / 6)))
      if (st.levels.length !== n) st.levels = new Float32Array(n)
      const target = new Float32Array(n)
      if (analyser && st.playing) {
        if (!bins || bins.length !== analyser.frequencyBinCount) bins = new Uint8Array(new ArrayBuffer(analyser.frequencyBinCount))
        analyser.getByteFrequencyData(bins)
        const hz = analyser.context.sampleRate / analyser.fftSize
        for (let i = 0; i < n; i++) {
          // Log scale: each point averages the bins of its own slice of the spectrum.
          const f0 = F_MIN * Math.pow(F_MAX / F_MIN, (i - 0.5) / (n - 1))
          const f1 = F_MIN * Math.pow(F_MAX / F_MIN, (i + 0.5) / (n - 1))
          const b0 = Math.max(1, Math.floor(f0 / hz)), b1 = Math.max(b0, Math.min(bins.length - 1, Math.ceil(f1 / hz)))
          let sum = 0
          for (let b = b0; b <= b1; b++) sum += bins[b]
          const v = sum / (b1 - b0 + 1) / 255
          // Speech and music lose energy up high: lift the right side a little.
          target[i] = Math.min(1, Math.pow(v, 1.2) * (0.95 + 0.6 * (i / n)))
        }
      }
      // Rise fast, fall slowly: a wave rather than flicker.
      let moving = false
      for (let i = 0; i < n; i++) {
        const cur = st.levels[i], t = reduced ? target[i] * 0.6 : target[i]
        st.levels[i] = cur + (t - cur) * (t > cur ? 0.5 : 0.09)
        if (st.levels[i] > 0.002) moving = true
      }
      // Light blur between neighbours.
      const y = new Float32Array(n)
      for (let i = 0; i < n; i++) y[i] = 0.25 * st.levels[Math.max(0, i - 1)] + 0.5 * st.levels[i] + 0.25 * st.levels[Math.min(n - 1, i + 1)]

      const top = 3, floor = h
      const px = (i: number) => (i / (n - 1)) * w
      const py = (i: number) => floor - y[i] * (floor - top)

      const grad = ctx.createLinearGradient(0, 0, w, 0)
      st.colors.forEach((c, i) => grad.addColorStop(i / (st.colors.length - 1), c))

      // Curve through every point (Catmull-Rom as cubic Béziers).
      const curve = () => {
        ctx.moveTo(px(0), py(0))
        for (let i = 0; i < n - 1; i++) {
          const p0 = Math.max(0, i - 1), p3 = Math.min(n - 1, i + 2)
          ctx.bezierCurveTo(
            px(i) + (px(i + 1) - px(p0)) / 6, py(i) + (py(i + 1) - py(p0)) / 6,
            px(i + 1) - (px(p3) - px(i)) / 6, py(i + 1) - (py(p3) - py(i)) / 6,
            px(i + 1), py(i + 1))
        }
      }

      ctx.globalCompositeOperation = 'source-over'
      ctx.beginPath()
      curve()
      ctx.lineTo(w, floor); ctx.lineTo(0, floor); ctx.closePath()
      ctx.globalAlpha = 0.8
      ctx.fillStyle = grad
      ctx.fill()
      // Fade the fill towards the bottom.
      ctx.globalAlpha = 1
      ctx.globalCompositeOperation = 'destination-out'
      const fade = ctx.createLinearGradient(0, top, 0, floor)
      fade.addColorStop(0, 'rgba(0,0,0,0)')
      fade.addColorStop(1, 'rgba(0,0,0,0.78)')
      ctx.fillStyle = fade
      ctx.fillRect(0, 0, w, h)
      // Bright edge with a soft glow.
      ctx.globalCompositeOperation = 'source-over'
      ctx.beginPath()
      curve()
      ctx.lineWidth = 1.6
      ctx.strokeStyle = grad
      ctx.shadowColor = st.colors[2]
      ctx.shadowBlur = 8
      ctx.globalAlpha = moving ? 0.95 : 0.35
      ctx.stroke()
      ctx.shadowBlur = 0
      ctx.globalAlpha = 1

      // Keep animating while there is sound or while it settles; then stop until play.
      if (st.playing || moving) st.raf = requestAnimationFrame(frame)
      else st.raf = 0
    }

    const start = () => { if (!st.raf) st.raf = requestAnimationFrame(frame) }
    st.wake = start
    start()
    const ro = new ResizeObserver(start)
    ro.observe(el)
    return () => { cancelAnimationFrame(st.raf); st.raf = 0; ro.disconnect() }
  }, [analyser])

  // Restart the loop when playback starts again.
  useEffect(() => { if (playing) state.current.wake() }, [playing])

  return <canvas ref={canvas} aria-hidden className={className} />
}
