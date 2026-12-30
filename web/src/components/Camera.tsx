import { Camera as Lens, ImageUp } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { t } from '../i18n'

export const photo = async (file: File) => createImageBitmap(file, { imageOrientation: 'from-image' })

/**
 * What the camera sees. `watch` looks at it again and again until it says true; `shot` takes one picture when somebody presses. Where a camera is not given to a
 * page (a site without https, a computer without one), a photo does the same.
 */
export function Camera({ watch, shot, frame }: { watch?: (v: HTMLVideoElement | ImageBitmap) => Promise<boolean>; shot?: (p: ImageBitmap) => void; frame: 'bars' | 'page' }) {
  const video = useRef<HTMLVideoElement>(null), [live, setLive] = useState<boolean | null>(null), [miss, setMiss] = useState(false), look = useRef(watch); look.current = watch
  useEffect(() => {
    let stream: MediaStream | null = null, off = false, timer = 0
    const turn = async () => { const v = video.current; if (off) return; if (v && v.readyState >= 2 && look.current && await look.current(v).catch(() => false)) return; timer = window.setTimeout(() => void turn(), 160) }
    void (async () => {
      try {
        stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: 'environment' }, width: { ideal: 1920 }, height: { ideal: 1080 } } })
        if (off) { stream.getTracks().forEach(x => x.stop()); return }
        const v = video.current!; v.srcObject = stream; await v.play(); setLive(true)
        await (stream.getVideoTracks()[0] as unknown as { applyConstraints(c: object): Promise<void> }).applyConstraints({ advanced: [{ focusMode: 'continuous' }] }).catch(() => {})
        if (look.current) void turn()
      } catch { if (!off) setLive(false) }
    })()
    return () => { off = true; window.clearTimeout(timer); stream?.getTracks().forEach(x => x.stop()) }
  }, [])
  const take = async () => { const v = video.current; if (v?.videoWidth && shot) shot(await createImageBitmap(v)) }
  const given = async (f?: File) => { if (!f) return; setMiss(false); try { const p = await photo(f); if (shot) shot(p); else if (watch && !await watch(p)) setMiss(true) } catch { setMiss(true) } }
  return (
    <div>
      <div className="camera" data-frame={frame} data-live={!!live}>
        <video ref={video} playsInline muted />
        {live ? <span className="camera-frame" /> : <p>{live === false ? t('Pas de caméra ici : une photo fera pareil.') : t('J\'ouvre la caméra…')}</p>}
      </div>
      <div className="mt-3 flex flex-wrap items-center justify-center gap-2">
        {live && shot && <button className="btn btn-primary" onClick={() => void take()}><Lens size={17} />{t('Prendre la photo')}</button>}
        <label className={`btn cursor-pointer ${live ? 'btn-ghost' : 'btn-primary'}`}><ImageUp size={17} />{t('Choisir une photo')}<input type="file" accept="image/*" capture={live === false ? 'environment' : undefined} className="sr-only" onChange={e => { void given(e.target.files?.[0]); e.target.value = '' }} /></label>
      </div>
      {miss && <p className="mt-2 text-center text-sm text-red-400" role="alert">{t('Je ne vois pas de code-barres sur cette photo.')}</p>}
    </div>
  )
}
