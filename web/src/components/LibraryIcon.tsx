import { Anchor, Atom, Baby, BookHeart, BookMarked, BookOpen, BookText, Brain, Castle, Compass, Crown, Feather, Flame, Ghost, GraduationCap, Headphones, Heart, Landmark, Layers, Leaf, Library as LibIcon, Mic, Moon, Music, Newspaper, Rocket, Scroll, ScrollText, Search, Skull, Sparkles, Star, Swords, TreePine, Utensils, Wand2, type LucideIcon } from 'lucide-react'
import type { Category, LibraryKind } from '../api'

/** The drawings a library may take in the menus. The names are kept by the server: never rename one. */
export const LIBRARY_ICONS: Record<string, LucideIcon> = {
  book: BookText, open: BookOpen, marked: BookMarked, heart: BookHeart, layers: Layers, scroll: ScrollText, parchment: Scroll, headphones: Headphones, mic: Mic, music: Music, shelf: LibIcon, newspaper: Newspaper,
  rocket: Rocket, atom: Atom, wand: Wand2, castle: Castle, swords: Swords, crown: Crown, sparkles: Sparkles, star: Star, moon: Moon, compass: Compass, anchor: Anchor, search: Search, ghost: Ghost, skull: Skull, flame: Flame, love: Heart,
  brain: Brain, school: GraduationCap, history: Landmark, feather: Feather, child: Baby, leaf: Leaf, forest: TreePine, kitchen: Utensils,
}
export const kindIcon = (k: LibraryKind, category?: Category | null, own?: string | null) => (own && LIBRARY_ICONS[own]) || (category === 'manhwa' ? ScrollText : category === 'magazine' ? Newspaper : ({ comic: Layers, manga: BookOpen, book: BookText, audiobook: Headphones, podcast: Mic }[k] ?? LibIcon))
