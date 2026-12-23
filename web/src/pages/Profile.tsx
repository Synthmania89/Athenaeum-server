import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Feather, Camera, Images, Home as HomeIcon, KeyRound, Languages, Palette, Type, User } from 'lucide-react'
import { useState } from 'react'
import { type AuthState, api, ApiError, type Home, isSquare } from '../api'
import { applyCardSize, CARD_MAX, CARD_MIN, saveCardSize, useCardSize } from '../cardSize'
import { SeriesPoster } from '../components/Cards'
import { useMe } from '../auth'
import { LanguagePicker } from '../components/LanguagePicker'
import { Toast } from '../components/Modal'
import { FONTS, savedFont } from '../fonts'
import { saveFont, savePref, saveTheme } from '../userPrefs'
import { SPOTLIGHT_SOURCES } from '../admin/System'
import { Avatar } from '../components/Avatar'
import { Coffee } from '../components/Coffee'
import { OwlPicker } from '../components/OwlPicker'
import { t } from '../i18n'
import { LogoPicker } from '../admin/Admin'
import { savedLogo, type LogoStyle } from '../components/Logo'
import { currentTheme, THEMES } from '../theme'

/** "My profile": language, look, password. */
export function ProfilePage() {
  const [spot, setSpot] = useState(() => { try { return localStorage.getItem('ath.home.spotlight') ?? '' } catch { return '' } })
  const me = useMe()
  const qc = useQueryClient()
  const [theme, setTheme] = useState(currentTheme)
  const [font, setFont] = useState(savedFont)
  const [logo, setLogo] = useState<LogoStyle>(() => savedLogo() ?? ((qc.getQueryData<AuthState>(['auth'])?.ui.logo as LogoStyle | undefined) ?? 'rainbow'))
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3000) }
  const [picking, setPicking] = useState(false)
  const uploadAvatar = async (file: File) => {
    const form = new FormData(); form.append('file', file)
    try { await api.post('api/me/avatar', form); await qc.invalidateQueries({ queryKey: ['me'] }); flash(t('Avatar enregistré.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const pickOwl = async (owl: string) => {
    try { await api.put('api/me/avatar', { owl }); await qc.invalidateQueries({ queryKey: ['me'] }); flash(t('Avatar enregistré.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }

  const changePassword = async () => {
    try { await api.put('api/me/password', { current, password: next }); setCurrent(''); setNext(''); flash(t('Mot de passe changé.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }

  return (
    <div className="mx-auto max-w-3xl px-4 pb-16 pt-20 sm:px-8">
      <div className="mb-8 flex items-center gap-4">
        <button onClick={() => setPicking(true)} className="group relative" title={t('Changer l\'avatar')}>
          <Avatar name={me.name} k={me.avatar} size={88} />
          <span className="absolute inset-0 grid place-items-center rounded-full bg-black/55 opacity-0 transition-opacity group-hover:opacity-100"><Camera size={24} /></span>
        </button>
        <div>
          <h1 className="text-2xl font-extrabold">{me.name}</h1><p className="text-sm text-dim">{me.isAdmin ? t('Administrateur') : t('Utilisateur')}</p>
          <div className="mt-2 flex gap-2">
            <button className="btn btn-ghost h-8 px-3 text-xs" onClick={() => setPicking(true)}><Feather size={14} />{t('Changer l\'avatar')}</button>
          </div>
        </div>
      </div>

      <Section icon={<Languages size={18} />} title={t('Langue')}><LanguagePicker compact save={me.preferences} /></Section>

      <Section icon={<Type size={18} />} title={t('Police')}>
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
          {FONTS.map(f => (
            <button key={f.id} onClick={() => { setFont(f.id); saveFont(f.id) }}
              className={`rounded-xl border px-3 py-3 text-left ${font === f.id ? 'border-accent bg-accent-soft' : 'border-line-dark hover:bg-white/5'}`} style={{ fontFamily: f.family }}>
              <div className="text-base font-semibold">{f.name}</div>
              <div className="text-xs text-dim">Aa Bb 123{f.note ? ` · ${f.note}` : ''}</div>
            </button>
          ))}
        </div>
      </Section>

      <Section icon={<Palette size={18} />} title={t('Thème')}>
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
          {THEMES.map(th => (
            <button key={th.id} onClick={() => { setTheme(th.id); saveTheme(th.id) }}
              className={`flex items-center gap-3 rounded-xl border px-3 py-2.5 text-left text-sm ${theme === th.id ? 'border-accent' : 'border-line-dark hover:bg-white/5'}`}
              style={{ background: th.cardGradient, color: th.text }}>
              <span className="h-5 w-5 shrink-0 rounded-full" style={{ background: th.accent }} />{t(th.name)}
            </button>
          ))}
        </div>
      </Section>

      <Section icon={<Feather size={18} />} title={t('Logo')}>
        <LogoPicker theme={theme} value={logo} onPick={s => { setLogo(s); savePref('ath.logo', s); window.dispatchEvent(new Event('ath:look')) }} />
      </Section>

      <Section icon={<Images size={18} />} title={t('Taille des cartes')}><CardSize /></Section>

      <Section icon={<HomeIcon size={18} />} title={t('Accueil')}>
        <label className="label">{t('En tête de l\'accueil (carrousel)')}</label>
        <select className="input max-w-sm" value={spot} onChange={e => { setSpot(e.target.value); savePref('ath.home.spotlight', e.target.value); void qc.invalidateQueries({ queryKey: ['home'] }) }}>
          <option value="">{t('Choix du serveur')}</option>
          {SPOTLIGHT_SOURCES.map(([k, l]) => <option key={k} value={k}>{t(l)}</option>)}
        </select>
      </Section>

      <Section icon={<KeyRound size={18} />} title={t('Mot de passe')}>
        {me.local ? (
          <div className="grid gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
            <div><label className="label">{t('Mot de passe actuel')}</label><input className="input" type="password" autoComplete="current-password" value={current} onChange={e => setCurrent(e.target.value)} /></div>
            <div><label className="label">{t('Nouveau mot de passe')}</label><input className="input" type="password" autoComplete="new-password" value={next} onChange={e => setNext(e.target.value)} /></div>
            <button className="btn btn-primary" disabled={!current || next.length < 6} onClick={() => void changePassword()}>{t('Changer')}</button>
          </div>
        ) : <p className="flex items-center gap-2 text-sm text-dim"><User size={15} />{t('Ce compte se connecte par un portail externe : le mot de passe se change dans ce portail.')}</p>}
      </Section>
      <Coffee className="mt-14" />
      <p className="mt-8 text-center text-xs text-dim">Athenaeum Server {qc.getQueryData<AuthState>(['auth'])?.version ?? ''}<br />{t('Construit par Synthmania et Nyx.')}</p>
      {picking && <OwlPicker value={me.avatar} onPick={pickOwl} onPhoto={uploadAvatar} onClose={() => setPicking(false)} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

/** Bigger or smaller posters on the home page, in the libraries and in a series, shown on real ones while the slider moves. */
function CardSize() {
  const size = useCardSize()
  const home = useQuery({ queryKey: ['home', 'cardSize'], queryFn: () => api.get<Home>('api/home?spotlight=off'), staleTime: 300_000 })
  // One of each kind first, so books and audiobooks are both there.
  const samples = (home.data?.libraries ?? []).map(l => ({ s: l.recentlyAdded[0], kind: l.library.kind })).filter(x => x.s).slice(0, 6)
  const percent = Math.round(size * 100)
  return (
    <>
      <div className="flex items-center gap-4">
        <span aria-hidden className="h-5 w-3.5 shrink-0 rounded-[3px] bg-white/25" />
        <input type="range" className="slider flex-1" min={CARD_MIN * 100} max={CARD_MAX * 100} step={5} value={percent} aria-label={t('Taille des cartes')} aria-valuetext={`${percent} %`}
          style={{ '--fill': `${(size - CARD_MIN) / (CARD_MAX - CARD_MIN) * 100}%` } as React.CSSProperties}
          onChange={e => applyCardSize(Number(e.target.value) / 100)} onPointerUp={() => saveCardSize(size)} onKeyUp={() => saveCardSize(size)} onBlur={() => saveCardSize(size)} />
        <span aria-hidden className="h-9 w-6 shrink-0 rounded-[4px] bg-white/25" />
        <span className="w-12 text-right text-sm font-semibold tabular-nums">{percent} %</span>
      </div>
      <p className="mt-3 text-sm text-dim">{t('Pour l\'accueil, les bibliothèques et les tomes d\'une série. Gardé avec votre compte, sur tous vos appareils.')}</p>
      {percent !== 100 && <button className="btn btn-ghost mt-3 h-8 px-3 text-xs" onClick={() => saveCardSize(1)}>{t('Taille normale')}</button>}
      {samples.length > 0 && <div className="row-scroll mt-5 items-end">{samples.map(x => <SeriesPoster key={x.s.id} s={x.s} kind={x.kind} square={isSquare(x.kind)} context="home" />)}</div>}
    </>
  )
}

function Section({ icon, title, children }: { icon: React.ReactNode; title: string; children: React.ReactNode }) {
  return (
    <section className="surface mb-5 rounded-2xl p-5">
      <h2 className="mb-4 flex items-center gap-2 font-bold"><span className="text-accent">{icon}</span>{title}</h2>
      {children}
    </section>
  )
}
