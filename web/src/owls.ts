/**
 * The owls people can have as their picture. An account keeps "owl:look-plumage-backdrop" (see Media/Owls.cs);
 * the drawings are public/avatars/<look>-<plumage>.webp and back-<backdrop>.webp, made by deploy/tools/logo/avatars.js.
 */
export interface Look { id: string; name: string }
export const LOOKS: { title: string; looks: Look[] }[] = [
  { title: 'Chouettes et hiboux', looks: [{ id: 'athena', name: 'Athéna' }, { id: 'barn', name: 'Effraie' }, { id: 'snowy', name: 'Harfang des neiges' }, { id: 'horned', name: 'Grand-duc' }] },
  { title: 'Personnages', looks: [
    { id: 'reader', name: 'Rat de bibliothèque' }, { id: 'listener', name: 'Mélomane' }, { id: 'coffee', name: 'Pause café' }, { id: 'sleeper', name: 'Marmotte' }, { id: 'scholar', name: 'Savante' },
    { id: 'wizard', name: 'Magicien' }, { id: 'detective', name: 'Détective' }, { id: 'pirate', name: 'Pirate' }, { id: 'knight', name: 'Chevalier' }, { id: 'queen', name: 'Reine' }, { id: 'rocker', name: 'Rockeuse' },
  ] },
  { title: 'Pour les enfants', looks: [
    { id: 'owlet', name: 'Bébé chouette' }, { id: 'egg', name: 'Dans l\'œuf' }, { id: 'unicorn', name: 'Licorne' }, { id: 'dino', name: 'Dinosaure' }, { id: 'astronaut', name: 'Astronaute' }, { id: 'hero', name: 'Super-héros' },
    { id: 'bunny', name: 'Lapin' }, { id: 'bee', name: 'Abeille' }, { id: 'robot', name: 'Robot' }, { id: 'flowers', name: 'Couronne de fleurs' }, { id: 'party', name: 'Jour de fête' },
  ] },
]
/** Plumages, with the colours of their swatch. */
export const PLUMAGES: { id: string; name: string; colours: string[] }[] = [
  { id: 'rainbow', name: 'Arc-en-ciel', colours: ['#e8263b', '#ff7a1f', '#ffc62b', '#35b557', '#2368e0', '#6b35d9'] },
  { id: 'violet', name: 'Violet', colours: ['#7a2fe0', '#b06bff', '#4a14a8'] },
  { id: 'blue', name: 'Bleu', colours: ['#2368e0', '#9ad6ff', '#16307f'] },
  { id: 'emerald', name: 'Émeraude', colours: ['#1f9a5a', '#c4e86a', '#0c5a48'] },
  { id: 'sun', name: 'Soleil', colours: ['#ffc62b', '#ff8a1f', '#b3202e'] },
  { id: 'rose', name: 'Rose', colours: ['#ff5c9a', '#ffd0e2', '#a81f5c'] },
  { id: 'candy', name: 'Bonbon', colours: ['#8fe3d0', '#ffb3d1', '#ffe08a', '#b39cff'] },
  { id: 'frost', name: 'Givre', colours: ['#ffffff', '#bfe3f7', '#8dbbd8'] },
  { id: 'wood', name: 'Bois', colours: ['#a8622c', '#f0c98d', '#6d3c1a'] },
  { id: 'ember', name: 'Braise', colours: ['#2a2430', '#ff8a3c', '#e8453b'] },
]
export const BACKDROPS: { id: string; name: string }[] = [
  { id: 'night', name: 'Nuit' }, { id: 'violet', name: 'Violet' }, { id: 'teal', name: 'Lagon' }, { id: 'forest', name: 'Forêt' }, { id: 'sky', name: 'Ciel' },
  { id: 'sun', name: 'Soleil' }, { id: 'rose', name: 'Rose' }, { id: 'ruby', name: 'Rubis' }, { id: 'cream', name: 'Crème' }, { id: 'slate', name: 'Ardoise' },
]

export interface OwlKey { look: string; plumage: string; backdrop: string }
const known = (list: { id: string }[], id: string | undefined) => list.some(x => x.id === id)
const ALL = LOOKS.flatMap(g => g.looks)
/** The parts of a stored key; the usual owl when there is none, or when it is a photo. */
export function parseOwl(key: string | null | undefined): OwlKey {
  const [look, plumage, backdrop] = key?.startsWith('owl:') ? key.slice(4).split('-') : []
  return { look: known(ALL, look) ? look : 'athena', plumage: known(PLUMAGES, plumage) ? plumage : 'rainbow', backdrop: known(BACKDROPS, backdrop) ? backdrop : 'night' }
}
export const owlKey = (o: OwlKey) => `owl:${o.look}-${o.plumage}-${o.backdrop}`
export const isPhoto = (key: string | null | undefined) => !!key && !key.startsWith('owl:')

const any = <T,>(list: T[]) => list[Math.floor(Math.random() * list.length)]
export const randomOwl = (): OwlKey => ({ look: any(ALL).id, plumage: any(PLUMAGES).id, backdrop: any(BACKDROPS).id })
