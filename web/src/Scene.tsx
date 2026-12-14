import type { ReactNode } from 'react'

/** Motyw ilustracji wyjazdu (dobiera serwer – Domain `TripThemes`). */
export type Theme = 'stadium' | 'mountains' | 'beach' | 'city' | 'islands' | 'lake'

export const themes: [Theme, string, string][] = [
  ['stadium', 'Stadion', '🏟️'],
  ['mountains', 'Góry i narty', '⛰️'],
  ['beach', 'Morze i plaża', '🏖️'],
  ['city', 'Miasto', '🏙️'],
  ['islands', 'Wyspy i klify', '🌊'],
  ['lake', 'Jezioro i las', '🌲'],
]

/**
 * Ilustracja wyjazdu: własne SVG (kilka kB, działa offline, bez praw autorskich do zdjęć).
 * Rozciąga się na szerokość karty; wysokość ustawia CSS (`.scene`).
 */
export function Scene({ theme, className = '' }: { theme: string | null | undefined; className?: string }) {
  const t = (themes.some(x => x[0] === theme) ? theme : 'city') as Theme
  return (
    <svg className={`scene ${className}`} viewBox="0 0 400 120" preserveAspectRatio="xMidYMid slice" aria-hidden="true" focusable="false">
      {scenes[t]}
    </svg>
  )
}

const sky = (id: string, top: string, bottom: string) => (
  <>
    <defs>
      <linearGradient id={id} x1="0" y1="0" x2="0" y2="1">
        <stop offset="0" stopColor={top} /><stop offset="1" stopColor={bottom} />
      </linearGradient>
    </defs>
    <rect width="400" height="120" fill={`url(#${id})`} />
  </>
)

const scenes: Record<Theme, ReactNode> = {
  // Wieczorny mecz: niebo o zmierzchu, jupitery, trybuny, murawa w pasy.
  stadium: (
    <>
      {sky('sk-stadium', '#1e3a8a', '#7c3aed')}
      <circle cx="330" cy="26" r="10" fill="#fde68a" opacity="0.9" />
      {[60, 340].map(x => (
        <g key={x}>
          <rect x={x - 2} y="22" width="4" height="58" fill="#cbd5e1" />
          <rect x={x - 14} y="14" width="28" height="10" rx="2" fill="#f8fafc" />
          <polygon points={`${x - 14},24 ${x + 14},24 ${x + 60},110 ${x - 60},110`} fill="#fef9c3" opacity="0.12" />
        </g>
      ))}
      <path d="M0 64 Q200 40 400 64 L400 92 L0 92 Z" fill="#334155" />
      <path d="M0 72 Q200 50 400 72 L400 92 L0 92 Z" fill="#475569" />
      {Array.from({ length: 26 }, (_, i) => (
        <circle key={i} cx={10 + i * 15} cy={70 - Math.sin((i / 25) * Math.PI) * 18} r="2.2"
          fill={['#ef4444', '#f8fafc', '#facc15', '#38bdf8'][i % 4]} opacity="0.85" />
      ))}
      <rect y="88" width="400" height="32" fill="#16a34a" />
      {Array.from({ length: 8 }, (_, i) => <rect key={i} x={i * 50} y="88" width="25" height="32" fill="#15803d" />)}
      <path d="M120 104 H280" stroke="#f0fdf4" strokeWidth="1.5" opacity="0.8" />
      <circle cx="200" cy="104" r="9" stroke="#f0fdf4" strokeWidth="1.5" fill="none" opacity="0.8" />
    </>
  ),
  // Ośnieżone szczyty, świerki, stok.
  mountains: (
    <>
      {sky('sk-mountains', '#38bdf8', '#e0f2fe')}
      <circle cx="320" cy="28" r="13" fill="#fde047" />
      <polygon points="0,96 70,30 140,96" fill="#64748b" />
      <polygon points="70,30 52,48 62,46 70,54 80,45 88,48" fill="#f8fafc" />
      <polygon points="90,100 190,14 290,100" fill="#475569" />
      <polygon points="190,14 164,38 178,35 190,46 203,34 216,38" fill="#f8fafc" />
      <polygon points="240,100 320,40 400,100" fill="#64748b" />
      <polygon points="320,40 304,54 314,52 320,60 328,51 336,54" fill="#f8fafc" />
      <path d="M0 96 Q120 80 220 94 T400 90 V120 H0 Z" fill="#f1f5f9" />
      {[30, 52, 300, 330, 360].map((x, i) => (
        <g key={i}><polygon points={`${x},${70 + (i % 2) * 6} ${x - 9},${98} ${x + 9},${98}`} fill="#166534" /><rect x={x - 1.5} y="98" width="3" height="5" fill="#713f12" /></g>
      ))}
      <path d="M150 120 Q190 100 250 96" stroke="#cbd5e1" strokeWidth="2" fill="none" />
    </>
  ),
  // Morze, słońce, plaża, parasol, palma.
  beach: (
    <>
      {sky('sk-beach', '#0ea5e9', '#bae6fd')}
      <circle cx="80" cy="34" r="16" fill="#fde047" />
      <rect y="66" width="400" height="30" fill="#0284c7" />
      <path d="M0 74 Q25 70 50 74 T100 74 T150 74 T200 74 T250 74 T300 74 T350 74 T400 74" stroke="#7dd3fc" strokeWidth="2" fill="none" />
      <path d="M0 86 Q25 82 50 86 T100 86 T150 86 T200 86 T250 86 T300 86 T350 86 T400 86" stroke="#38bdf8" strokeWidth="2" fill="none" />
      <path d="M0 94 Q100 86 200 92 T400 90 V120 H0 Z" fill="#fcd34d" />
      <path d="M330 110 Q326 80 338 58" stroke="#92400e" strokeWidth="4" fill="none" />
      {[[-34, 10], [-18, -6], [8, -8], [26, 6]].map(([dx, dy], i) => (
        <path key={i} d={`M338 58 q${dx / 2} ${dy - 10} ${dx} ${dy + 4}`} stroke="#15803d" strokeWidth="5" fill="none" strokeLinecap="round" />
      ))}
      <path d="M200 106 L206 80" stroke="#475569" strokeWidth="2" />
      <path d="M182 84 Q206 64 230 80 Z" fill="#ef4444" />
      <path d="M194 79 Q206 66 218 76" fill="#fef2f2" opacity="0.7" />
      <path d="M300 50 q6 -5 12 0 q6 -5 12 0" stroke="#f8fafc" strokeWidth="2" fill="none" />
    </>
  ),
  // Panorama miasta o zachodzie słońca, okna, rzeka.
  city: (
    <>
      {sky('sk-city', '#fb923c', '#fde68a')}
      <circle cx="200" cy="72" r="26" fill="#fef3c7" opacity="0.9" />
      {[[0, 50, 40], [38, 34, 30], [66, 60, 26], [92, 22, 34], [124, 44, 28], [150, 30, 22], [170, 52, 30],
        [198, 18, 24], [220, 40, 36], [254, 28, 26], [278, 56, 32], [308, 36, 24], [330, 48, 30], [358, 30, 42]].map(([x, top, w], i) => (
        <g key={i}>
          <rect x={x} y={top + 30} width={w} height={90 - top} fill={i % 2 ? '#7c2d12' : '#9a3412'} />
          {Array.from({ length: Math.floor((70 - top) / 12) }, (_, r) => (
            <rect key={r} x={x + 5} y={top + 38 + r * 12} width={w - 10} height="3" fill="#fde68a" opacity={0.35 + ((r + i) % 3) * 0.2} />
          ))}
        </g>
      ))}
      <path d="M205 48 v-16 l4 -6 l4 6 v16" fill="#7c2d12" />
      <rect y="104" width="400" height="16" fill="#1e40af" />
      <path d="M0 110 H400" stroke="#93c5fd" strokeWidth="1" strokeDasharray="12 10" opacity="0.7" />
    </>
  ),
  // Zielone klify nad oceanem, wodospad, mewy (Wyspy Owcze, Islandia).
  islands: (
    <>
      {sky('sk-islands', '#64748b', '#cbd5e1')}
      <ellipse cx="90" cy="30" rx="40" ry="10" fill="#f1f5f9" opacity="0.8" />
      <ellipse cx="290" cy="22" rx="50" ry="11" fill="#f8fafc" opacity="0.7" />
      <rect y="78" width="400" height="42" fill="#1e3a5f" />
      <path d="M0 88 Q30 84 60 88 T120 88 T180 88 T240 88 T300 88 T360 88 T420 88" stroke="#5b7fa6" strokeWidth="1.5" fill="none" />
      <path d="M0 50 L120 40 L150 52 L150 96 L0 96 Z" fill="#4d7c0f" />
      <path d="M150 52 L150 96 L136 96 Z" fill="#3f3f46" />
      <path d="M250 62 L330 30 L400 44 L400 100 L262 100 Z" fill="#65a30d" />
      <path d="M262 100 L250 62 L258 100 Z" fill="#3f3f46" />
      <rect x="296" y="46" width="5" height="52" fill="#e0f2fe" opacity="0.9" />
      <polygon points="350,108 362,58 374,108" fill="#57534e" />
      <polygon points="362,58 358,72 368,72" fill="#65a30d" />
      {[[200, 30], [218, 40], [180, 44]].map(([x, y], i) => (
        <path key={i} d={`M${x} ${y} q5 -4 10 0 q5 -4 10 0`} stroke="#334155" strokeWidth="1.5" fill="none" />
      ))}
      <path d="M60 50 l6 -6 l6 6 v8 h-12 Z" fill="#b91c1c" />
    </>
  ),
  // Jezioro, las, pomost i żaglówka.
  lake: (
    <>
      {sky('sk-lake', '#7dd3fc', '#ecfeff')}
      <circle cx="300" cy="30" r="12" fill="#fde047" />
      <path d="M0 62 Q100 50 200 60 T400 56 V80 H0 Z" fill="#4d7c0f" />
      {Array.from({ length: 22 }, (_, i) => {
        const x = i * 19 + 4, h = 22 + ((i * 7) % 12)
        return <polygon key={i} points={`${x},${72 - h} ${x - 8},72 ${x + 8},72`} fill={i % 3 ? '#166534' : '#14532d'} />
      })}
      <rect y="72" width="400" height="48" fill="#0e7490" />
      <path d="M20 86 H120 M200 96 H330 M60 108 H180" stroke="#67e8f9" strokeWidth="1.5" opacity="0.6" />
      <path d="M232 92 L262 92 L256 98 L238 98 Z" fill="#f8fafc" />
      <path d="M247 92 V68 L264 90 Z" fill="#fef3c7" />
      <path d="M0 104 H90" stroke="#92400e" strokeWidth="5" />
      {[12, 40, 68].map(x => <path key={x} d={`M${x} 104 V116`} stroke="#78350f" strokeWidth="3" />)}
    </>
  ),
}
