import recording from './page.mp3?inline'

/**
 * The sound of a page: a sheet of paper lifted, turned and laid down. A real recording (Owlish Media, CC0 1.0), kept inside the reader
 * so that it also works offline. No two turns are alike: each has its own speed, brightness and strength, and goes to its side.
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
export function playPageTurn(to: -1 | 0 | 1 = 0, volume = 0.6) {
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
      src.playbackRate.value = about(1.04, 0.09)
      // Thin paper is brighter than thick paper.
      const tone = c.createBiquadFilter()
      tone.type = 'highshelf'; tone.frequency.value = 3800; tone.gain.value = Math.random() * 7 - 4
      const gain = c.createGain()
      gain.gain.value = about(volume, 0.18)
      const pan = c.createStereoPanner()
      pan.pan.setValueAtTime(-to * 0.35, now)
      pan.pan.linearRampToValueAtTime(to * 0.45, now + 0.4)
      src.connect(tone).connect(gain).connect(pan).connect(c.destination)
      src.start(now)
    }).catch(() => { /* cannot be played here */ })
  } catch { /* audio not available */ }
}
