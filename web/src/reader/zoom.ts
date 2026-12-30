import { useEffect, useRef, useState } from 'react'
import { typingOrDialog } from './Reader'

/** The closest look at a page. */
const MOST = 6
const between = (v: number, a: number, b: number) => Math.min(b, Math.max(a, v))
type At = (x: number, y: number) => { x: number; y: number }

/**
 * Looking closely at a page: two fingers, Ctrl and the wheel, the keys + and -, or a double click. The page is then larger than the
 * window (`box`), and a finger or the mouse drags it in any direction. `stage` is what grows: it fills the box and starts at its corner.
 */
class Look {
  z = 1
  box: HTMLElement | null = null
  stage: HTMLElement | null = null
  /** The page has just been turned: it is shown from its first corner until the reader moves it. */
  private fresh: 'ltr' | 'rtl' | null = null
  private pinch: { d: number; z: number; u: { x: number; y: number } } | null = null
  private drag: { x: number; y: number; left: number; top: number; on: boolean } | null = null
  private dragged = false
  /** One finger on a page seen closely, and the page that goes on a little when it lets go. */
  private finger: { x: number; y: number; left: number; top: number; at: number; vx: number; vy: number; on: boolean } | null = null
  private glide = 0
  private texts = new Set<HTMLElement>()
  /** Called when the reader starts to look closely, or to move the page: the bars go out of the way. */
  moved = () => {}
  private pinched = -1e9
  private still = 0
  constructor(private set: (z: number) => void) {}
  /** In steps of 5 %: two fingers move sixty times a second, and the whole reader is not drawn again each time. */
  private tell(z: number) { this.set(z === 1 ? 1 : Math.max(1.05, Math.round(z * 20) / 20)) }

  /** What is under a point of the box, whatever the zoom. */
  private under(x: number, y: number) { const b = this.box!; return { x: (b.scrollLeft + x) / this.z, y: (b.scrollTop + y) / this.z } }
  private inBox(p: { x: number; y: number }) { const r = this.box!.getBoundingClientRect(); return { x: p.x - r.left, y: p.y - r.top } }

  /** Zoom to z with the place `u` of the page under the point (x, y) of the box. */
  private to(z: number, x: number, y: number, u = this.under(x, y)) {
    const b = this.box, s = this.stage
    if (!b || !s) return
    this.z = z = between(z, 1, MOST)
    s.style.transform = z === 1 ? '' : `scale(${z})`
    // Left to the browser, a finger that starts downwards could only go down: seen closely, the page follows it anywhere.
    b.style.touchAction = z === 1 ? '' : 'none'
    for (const t of this.texts) if (t.isConnected) t.style.touchAction = z === 1 ? 'pan-x pan-y' : 'none'; else this.texts.delete(t)
    b.scrollLeft = u.x * z - x
    b.scrollTop = u.y * z - y
    this.tell(z)
    this.settle()
  }
  /** Closer or farther, around the middle of the window. */
  by = (f: number) => { const b = this.box; if (b) this.to(this.z * f < 1.05 ? 1 : this.z * f, b.clientWidth / 2, b.clientHeight / 2) }
  reset = () => { const b = this.box; if (b) this.to(1, b.clientWidth / 2, b.clientHeight / 2) }
  /** A drag, or two fingers, is not a tap nor a swipe. */
  busy = () => this.z > 1 || !!this.pinch || performance.now() - this.pinched < 400

  /** The page was turned: the same zoom, from the corner where reading starts. */
  turned = (dir: 'ltr' | 'rtl') => { this.fresh = dir; this.corner() }
  arrived = () => { if (this.fresh) this.corner(); this.settle() }
  private corner() {
    const b = this.box, s = this.stage
    if (!b || !s) return
    const r = b.getBoundingClientRect()
    const list = [...s.querySelectorAll('img')].map(i => i.getBoundingClientRect()).filter(q => q.width > 0 && q.height > 0)
    const all = list.length ? list : [s.getBoundingClientRect()]
    const left = Math.min(...all.map(q => q.left)) - r.left + b.scrollLeft, right = Math.max(...all.map(q => q.right)) - r.left + b.scrollLeft
    const top = Math.min(...all.map(q => q.top)) - r.top + b.scrollTop, bottom = Math.max(...all.map(q => q.bottom)) - r.top + b.scrollTop
    b.scrollLeft = right - left <= b.clientWidth + 1 ? (left + right - b.clientWidth) / 2 : this.fresh === 'rtl' ? right - b.clientWidth : left
    b.scrollTop = bottom - top <= b.clientHeight + 1 ? (top + bottom - b.clientHeight) / 2 : top
  }

  /** Once the page is still, the pictures on screen are asked for again at the size they are seen. */
  settle = () => { window.clearTimeout(this.still); if (this.z > 1.2) this.still = window.setTimeout(() => this.sharpen(), 350) }
  private sharpen() {
    const b = this.box, s = this.stage
    if (!b || !s) return
    const r = b.getBoundingClientRect(), dpr = Math.min(window.devicePixelRatio || 1, 2)
    for (const im of s.querySelectorAll('img')) {
      const q = im.getBoundingClientRect()
      if (!im.complete || !im.naturalWidth || q.bottom < r.top || q.top > r.bottom) continue
      const url = new URL(im.src), had = Number(url.searchParams.get('w')), want = Math.min(2400, Math.ceil(q.width * dpr / 200) * 200)
      if (!had || want <= had) continue
      url.searchParams.set('w', String(want))
      const was = im.src, more = new Image()
      more.onload = () => { if (im.isConnected && im.src === was) im.src = more.src }
      more.src = url.href
    }
  }

  private coast(vx: number, vy: number) {
    const b = this.box
    if (!b || Math.hypot(vx, vy) < 0.15) return
    let last = performance.now(), left = b.scrollLeft, top = b.scrollTop
    const step = (now: number) => {
      const dt = Math.min(40, Math.max(0, now - last)); last = now
      left -= vx * dt; top -= vy * dt
      b.scrollLeft = left; b.scrollTop = top
      const slow = Math.pow(0.95, dt / 16); vx *= slow; vy *= slow
      if (Math.hypot(vx, vy) > 0.03 && this.z > 1) this.glide = requestAnimationFrame(step)
    }
    this.glide = requestAnimationFrame(step)
  }

  private roomy() { const b = this.box; return !!b && (b.scrollWidth > b.clientWidth + 1 || b.scrollHeight > b.clientHeight + 1) }

  /** Listen to the box, or to the text of an EPUB, which is a document of its own: `at` says where its points are in the window. */
  watch(el: HTMLElement | Document, at: At, double: boolean) {
    const off = new AbortController(), signal = off.signal
    const on = (name: string, f: (e: never) => void, o: AddEventListenerOptions = {}) => el.addEventListener(name, f as (e: Event) => void, { signal, ...o })
    const two = (e: TouchEvent) => {
      const a = this.inBox(at(e.touches[0].clientX, e.touches[0].clientY)), c = this.inBox(at(e.touches[1].clientX, e.touches[1].clientY))
      return { d: Math.max(1, Math.hypot(a.x - c.x, a.y - c.y)), x: (a.x + c.x) / 2, y: (a.y + c.y) / 2 }
    }
    const put = (t: Touch) => { const p = at(t.clientX, t.clientY); this.finger = this.z > 1 && this.box ? { ...p, left: this.box.scrollLeft, top: this.box.scrollTop, at: performance.now(), vx: 0, vy: 0, on: false } : null }
    on('touchstart', (e: TouchEvent) => {
      this.fresh = null
      cancelAnimationFrame(this.glide)
      this.finger = null
      if (e.touches.length !== 2) { this.pinch = null; if (e.touches.length === 1) put(e.touches[0]); return }
      if (e.cancelable) e.preventDefault()
      const p = two(e)
      this.pinch = { d: p.d, z: this.z, u: this.under(p.x, p.y) }
      this.moved()
    }, { passive: false })
    on('touchmove', (e: TouchEvent) => {
      const f = this.finger, b = this.box
      if (f && b && e.touches.length === 1) {
        const p = at(e.touches[0].clientX, e.touches[0].clientY), dx = p.x - f.x, dy = p.y - f.y, now = performance.now(), dt = Math.max(1, now - f.at)
        if (!f.on && Math.hypot(dx, dy) < 6) return
        if (!f.on) { f.on = true; this.moved() }
        if (e.cancelable) e.preventDefault()
        // Kept apart from the box, which rounds: a slow finger would lose its way.
        const left = between(f.left - dx, 0, b.scrollWidth - b.clientWidth), top = between(f.top - dy, 0, b.scrollHeight - b.clientHeight)
        b.scrollLeft = left; b.scrollTop = top
        this.finger = { ...p, left, top, at: now, vx: f.vx * 0.4 + dx / dt * 0.6, vy: f.vy * 0.4 + dy / dt * 0.6, on: true }
        return
      }
      if (!this.pinch || e.touches.length !== 2) return
      if (e.cancelable) e.preventDefault()
      const p = two(e)
      this.to(this.pinch.z * p.d / this.pinch.d, p.x, p.y, this.pinch.u)
    }, { passive: false })
    const lift = (e: TouchEvent) => {
      const f = this.finger
      this.finger = null
      if (f?.on) { this.pinched = performance.now(); if (performance.now() - f.at < 60) this.coast(f.vx, f.vy) }
      if (!this.pinch) return
      this.pinch = null
      this.pinched = performance.now()
      if (this.z < 1.05) this.reset()
      // The finger that stays goes on with the page.
      if (e.touches.length === 1) put(e.touches[0])
    }
    on('touchend', lift); on('touchcancel', lift)
    // Safari zooms the whole window with two fingers, whatever the page says.
    on('gesturestart', (e: Event) => e.preventDefault(), { passive: false })

    on('wheel', (e: WheelEvent) => {
      this.fresh = null
      if (!e.ctrlKey) return
      e.preventDefault()
      const p = this.inBox(at(e.clientX, e.clientY)), z = this.z * Math.exp(-between(e.deltaY, -30, 30) * 0.0075)
      this.to(z < 1.03 ? 1 : z, p.x, p.y)
      this.moved()
    }, { passive: false })

    // Fingers drag by themselves; the mouse needs help.
    on('pointerdown', (e: PointerEvent) => {
      this.dragged = false
      this.fresh = null
      if (e.pointerType !== 'mouse' || e.button !== 0 || !this.roomy() || (e.target as Element | null)?.closest?.('button, input, select, [data-word]')) return
      const p = at(e.clientX, e.clientY), b = this.box!
      this.drag = { ...p, left: b.scrollLeft, top: b.scrollTop, on: false }
    })
    on('mousedown', (e: MouseEvent) => { if (this.z > 1 && this.drag) e.preventDefault() })
    on('pointermove', (e: PointerEvent) => {
      const b = this.box
      if (e.pointerType !== 'mouse' || !b) return
      const d = this.drag, hand = (d?.on ? 'grabbing' : this.z > 1 || (double && this.roomy()) ? 'grab' : '')
      const face = el instanceof HTMLElement ? el : el.documentElement
      if (face.style.cursor !== hand) face.style.cursor = hand
      if (!d) return
      if (!(e.buttons & 1)) { this.drag = null; return }
      const p = at(e.clientX, e.clientY)
      if (!d.on) {
        if (Math.hypot(p.x - d.x, p.y - d.y) < 5) return
        d.on = this.dragged = true
        this.moved()
        try { (e.target as Element).setPointerCapture(e.pointerId) } catch { /* the drag stops at the edge of the window */ }
      }
      b.scrollLeft = d.left - (p.x - d.x)
      b.scrollTop = d.top - (p.y - d.y)
    })
    const drop = () => { this.drag = null }
    on('pointerup', drop); on('pointercancel', drop)
    // The click that ends a drag does not turn the page.
    const click = (e: Event) => { if (!this.dragged && performance.now() - this.pinched > 400) return; this.dragged = false; e.stopImmediatePropagation(); e.preventDefault() }
    ;(el instanceof HTMLElement ? el : el.defaultView ?? el).addEventListener('click', click, { signal, capture: true })
    if (double) on('dblclick', (e: MouseEvent) => {
      const x = e.clientX / window.innerWidth
      if (x < 0.3 || x > 0.7) return
      const p = this.inBox(at(e.clientX, e.clientY))
      this.to(this.z > 1 ? 1 : 2.5, p.x, p.y)
    })
    return () => { off.abort(); cancelAnimationFrame(this.glide) }
  }

  /** The text of an EPUB, in its frame: the frame grows with the page, and so do the distances inside it. */
  within = (doc: Document) => {
    const frame = doc.defaultView?.frameElement
    if (!frame) return
    this.texts.add(doc.documentElement)
    doc.documentElement.style.touchAction = this.z === 1 ? 'pan-x pan-y' : 'none'
    this.watch(doc, (x, y) => { const r = frame.getBoundingClientRect(); return { x: r.left + x * this.z, y: r.top + y * this.z } }, false)
  }
}

/** `mode`: when it changes, the box is another one. `pages`: pictures, where a double click looks closer. */
export function useZoom(mode: string, pages = true) {
  const [level, setLevel] = useState(1)
  const [look] = useState(() => new Look(setLevel))
  const box = useRef<HTMLDivElement>(null)
  const stage = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const b = box.current
    if (!b) return
    look.box = b; look.stage = stage.current; look.z = 1
    if (stage.current) stage.current.style.transform = ''
    b.style.touchAction = ''
    setLevel(1)
    const off = look.watch(b, (x, y) => ({ x, y }), pages)
    b.addEventListener('scroll', look.settle, { passive: true })
    const onKey = (e: KeyboardEvent) => {
      if (typingOrDialog(e) || e.ctrlKey || e.metaKey || e.altKey) return
      if (e.key === '+' || e.key === '=') look.by(1.25)
      else if (e.key === '-') look.by(0.8)
      else if (e.key === '0') look.reset()
      else return
      e.preventDefault()
    }
    window.addEventListener('keydown', onKey)
    return () => { off(); b.removeEventListener('scroll', look.settle); window.removeEventListener('keydown', onKey); look.box = look.stage = null }
  }, [look, mode, pages])
  return { box, stage, level, look }
}
export type Zoom = ReturnType<typeof useZoom>
