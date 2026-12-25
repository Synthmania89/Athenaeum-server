/*
 * The window that hangs from a button of the header (who is here, the bell). On a phone, a sheet that comes from the bottom. One at a time.
 */
let headerPopOpen = null
function headerPop({ label, title, closeText, closeIcon, html, onOpen, onClose, onClick }) {
  let el = null, back = null
  const anchor = () => [...document.querySelectorAll('header button')].find(b => b.getAttribute('aria-label') === label())
  function place() {
    if (!el) return
    const b = anchor()?.getBoundingClientRect()
    if (!b || innerWidth < 640) { el.style.top = el.style.left = ''; return }
    const w = el.offsetWidth, left = Math.min(innerWidth - w - 12, Math.max(12, b.left + b.width / 2 - w / 2))
    el.style.left = `${left}px`; el.style.top = `${b.bottom + 14}px`; el.style.setProperty('--tip', `${b.left + b.width / 2 - left}px`)
  }
  function close() {
    if (!el) return
    const b = anchor()
    back.remove(); el.remove(); el = back = null; headerPopOpen = null
    onClose?.(); b?.focus({ preventScroll: true })
  }
  function open() {
    headerPopOpen?.()
    headerPopOpen = close
    back = document.createElement('div'); back.className = 'ah-back'; back.addEventListener('click', close)
    el = document.createElement('section'); el.className = 'ah-pop'; el.tabIndex = -1; el.setAttribute('role', 'dialog'); el.setAttribute('aria-label', title())
    el.innerHTML = html()
    const x = document.createElement('button'); x.className = 'ae-icon-btn ah-x'; x.setAttribute('aria-label', closeText()); x.innerHTML = closeIcon; x.addEventListener('click', close)
    el.querySelector('header').append(x)
    el.addEventListener('click', e => onClick(e, close))
    document.body.append(back, el)
    onOpen(el); place(); el.focus({ preventScroll: true })
  }
  window.addEventListener('keydown', e => { if (el && e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); close() } }, true)
  window.addEventListener('resize', place)
  return { get el() { return el }, toggle: () => (el ? close() : open()), close }
}
/** A link of the interface, unless it is opened in another tab. */
function headerLink(A, e, close) {
  const a = e.target.closest('[data-nav]')
  if (!a || e.ctrlKey || e.metaKey || e.shiftKey) return false
  e.preventDefault(); close(); A.navigate(a.dataset.nav); return true
}
