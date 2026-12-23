import { Heart } from 'lucide-react'
import { t } from '../i18n'

/** A small thank-you to whoever wants to support the project. In the profile and in the dashboard, never on the home page. */
export function Coffee({ className = '' }: { className?: string }) {
  return (
    <a href="https://ko-fi.com/L8H62CY64I" target="_blank" rel="noreferrer" className={`coffee ${className}`}>
      <span className="coffee-owl"><img src="avatars/coffee-rainbow.webp" alt="" width={104} height={104} loading="lazy" draggable={false} /></span>
      <span className="min-w-0">
        <b>{t('Offrez un café à cette chouette')}<Heart size={17} fill="currentColor" aria-hidden /></b>
        <span>{t('Athenaeum se fait le soir, après le travail. Merci du fond du cœur !')}</span>
      </span>
    </a>
  )
}
