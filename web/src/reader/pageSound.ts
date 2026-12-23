import recording from './page.mp3?inline'

/**
 * The sound of a page: a sheet of paper lifted, turned and laid down. A recording by oxidvideos (Pixabay), kept inside the
 * reader so that it also works offline. Played as it is, with just enough of a difference from one turn to the next, and towards its side.
 */
let ctx: AudioContext | null = null
let sheet: Promise<AudioBuffer> | null = null

const KEY = 'ath.reader.sound'

export const pageSoundOn = () => { try { return localStorage.getItem(KEY) !== 'off' } catch { return true } }

function load(c: AudioContext) {
  const text = atob(recording.slice(recording.indexOf(',') + 1))
  const bytes = new Uint8Array(text.length)
  for (let i = 0; i < text.length; i++) bytes[i] = text.charCodeAt(i)
  return c.decodeAudioData(bytes.buffer)
}

const about = (n: number, spread: number) => n * (1 - spread + Math.random() * spread * 2)

/** `to`: the side the page goes to, -1 left, 1 right. */
export function playPageTurn(to: -1 | 0 | 1 = 0, volume = 0.9) {
  if (!pageSoundOn()) return
  try {
    const c = (ctx ??= new AudioContext())
    if (c.state === 'suspended') void c.resume()
    sheet ??= load(c)
    const asked = c.currentTime
    void sheet.then(buffer => {
      // The first one has to be decoded: too late, and it would be the sound of another page.
      if (c.currentTime - asked > 0.25) return
      const now = c.currentTime
      const src = c.createBufferSource()
      src.buffer = buffer
      src.playbackRate.value = about(1, 0.04)
      const gain = c.createGain()
      gain.gain.value = about(volume, 0.08)
      const pan = c.createStereoPanner()
      pan.pan.setValueAtTime(-to * 0.2, now)
      pan.pan.linearRampToValueAtTime(to * 0.3, now + 0.45)
      src.connect(gain).connect(pan).connect(c.destination)
      src.start(now)
    }).catch(() => { /* cannot be played here */ })
  } catch { /* audio not available */ }
}
