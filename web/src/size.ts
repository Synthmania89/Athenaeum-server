import { locale, t } from './i18n'

/** A weight as people say it: "1,4 Go", "320 Mo". */
export const weigh = (bytes: number) => { const n = (v: number, d: number) => v.toLocaleString(locale(), { maximumFractionDigits: d }); return bytes >= 1099511627776 ? `${n(bytes / 1099511627776, 2)} ${t('To')}` : bytes >= 1073741824 ? `${n(bytes / 1073741824, 1)} ${t('Go')}` : bytes >= 1048576 ? `${n(bytes / 1048576, 0)} ${t('Mo')}` : `${n(Math.ceil(bytes / 1024), 0)} ${t('Ko')}` }
