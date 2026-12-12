import { Activity, Boxes, Braces, Cable, CircleCheck, Database, GitBranch, Globe, KeyRound, Layers, Network, Workflow } from 'lucide-react'

type Scene = 'data' | 'code' | 'routing' | 'build'
const subjects: Record<string, { hue: string; scene: Scene; mark: string | typeof Boxes }> = {
  architecture: { hue: 'blue', scene: 'build', mark: Boxes },
  caching: { hue: 'red', scene: 'data', mark: Layers },
  cicd: { hue: 'green', scene: 'routing', mark: Workflow },
  csharp: { hue: 'violet', scene: 'code', mark: 'C#' },
  'csharp-30-aspnet': { hue: 'blue', scene: 'code', mark: 'ASP' },
  'data-access': { hue: 'violet', scene: 'data', mark: 'EF' },
  databases: { hue: 'blue', scene: 'data', mark: Database },
  docker: { hue: 'ocean', scene: 'build', mark: 'docker' },
  dotnet: { hue: 'violet', scene: 'build', mark: '.NET' },
  git: { hue: 'orange', scene: 'routing', mark: GitBranch },
  http: { hue: 'green', scene: 'code', mark: Globe },
  kubernetes: { hue: 'blue', scene: 'routing', mark: 'k8s' },
  messaging: { hue: 'orange', scene: 'routing', mark: 'rabbit' },
  rabbitmq: { hue: 'orange', scene: 'routing', mark: 'rabbit' },
  networking: { hue: 'ocean', scene: 'routing', mark: Cable },
  observability: { hue: 'green', scene: 'data', mark: Activity },
  security: { hue: 'red', scene: 'build', mark: KeyRound },
  sql: { hue: 'ocean', scene: 'data', mark: 'SQL' },
  testing: { hue: 'green', scene: 'code', mark: CircleCheck },
}
export const courseStyle = (key: string) => subjects[key] ?? { hue: 'blue', scene: 'code' as const, mark: Braces }

export function SubjectMark({ subject }: { subject: string }) {
  const Mark = courseStyle(subject).mark
  return <span className="course-mark" aria-hidden="true">
    {Mark === 'rabbit' ? <svg width="36" height="36" viewBox="0 0 36 36"><path fill="currentColor" fillRule="evenodd" d="M3 2h7v11h5V2h7v11h10q2 0 2 2v16q0 3-3 3H5q-3 0-3-3V4q0-2 1-2zm18 17v7h7v-7z" /></svg>
      : Mark === 'docker' ? <svg width="42" viewBox="0 0 42 30" fill="currentColor">
        <path d="M1 15h29q3-1 2-3l-1-5q6 1 6 6l5 1q-3 4-7 4-3 10-17 10Q4 28 1 15" />
        {[[5,10],[10,10],[15,10],[20,10],[25,10],[10,5],[15,5],[20,5],[15,0]].map(([x,y]) => <rect key={x+':'+y} x={x} y={y} width="4" height="4" />)}
      </svg> : typeof Mark === 'string' ? <b>{Mark}</b> : <Mark size={34} strokeWidth={1.9} />}
  </span>
}

function Tile({ x, y, size = 1, solid = false }: { x: number; y: number; size?: number; solid?: boolean }) {
  return <g transform={`translate(${x} ${y}) scale(${size})`} fill="var(--paper)" strokeWidth="1.4">
    <path d="M-40 0 0-20 40 0v29L0 49l-40-20Z" />
    <path d="m0 20 40-20v29L0 49Z" fill="var(--shade)" />
    <path d="M-40 0 0-20 40 0 0 20Z" fill={solid ? 'currentColor' : 'var(--surface)'} />
    <path d="m-31 16 17 8m-17 0 10 5" strokeWidth="3" />
  </g>
}

function Terminal() {
  return <g transform="translate(112 30) skewY(-8)" strokeWidth="1.6">
    <rect x="12" y="12" width="162" height="102" rx="9" fill="var(--shade)" />
    <rect width="162" height="102" rx="9" fill="var(--paper)" />
    <path d="M0 20H162" />
    {[12,21,30].map(x => <circle key={x} cx={x} cy="10" r="2" fill="currentColor" />)}
    <path strokeWidth="5" d="M19 37h28m10 0h48M32 52h29m10 0h61M32 67h43m10 0h22M19 82h38" />
    <rect x="103" y="64" width="84" height="54" rx="8" fill="currentColor" />
    <path d="m129 81-10 10 10 10m31-20 10 10-10 10m-10-26-11 32" stroke="var(--paper)" strokeWidth="3" />
  </g>
}
function DataStack() {
  return <g strokeWidth="1.7">
    {[90,64,38].map((y,i) => <g key={y} transform={`translate(190 ${y})`}>
      <path fill={i === 1 ? 'var(--shade)' : 'var(--paper)'} d="M-51 0v26a51 18 0 0 0 102 0V0Z" />
      <ellipse rx="51" ry="18" fill={i === 2 ? 'currentColor' : 'var(--surface)'} />
      <path d="m-39 21 9 4" strokeWidth="4" />
    </g>)}
    <rect x="223" y="78" width="82" height="47" rx="6" fill="var(--paper)" />
    <path strokeWidth="3.5" d="m231 111 19-14 17 8 27-20m-13 2 13-2-1 12" />
  </g>
}

// Self-contained subject illustrations, drawn from the same small set of primitives as the map.
export function CourseIllustration({ subject }: { subject: string }) {
  const { scene, mark } = courseStyle(subject)
  const Mark = typeof mark === 'string' ? Network : mark
  return <svg className="course-art" aria-hidden="true" viewBox="0 0 370 164" fill="none" stroke="currentColor" strokeLinecap="round" strokeLinejoin="round">
    <g opacity=".18">
      {[0,1,2,3,4,5,6,7,8,9].map(n => <path key={n} d={`M${n*44-150} 164l328-164 M${n*44-150} 0l328 164`} />)}
    </g>
    <path d="M-12 84h60l40-21h42m-88 97 64-32h64l160-81h54M82-5l150 76h46l68 35h56" strokeWidth="2" strokeDasharray="4 6" opacity=".55" />
    <g fill="var(--paper)" strokeWidth="2"><circle cx="48" cy="84" r="4" /><circle cx="106" cy="128" r="4" /><circle cx="330" cy="47" r="4" /></g>
    {scene === 'code' && <><Terminal /><Tile x={60} y={99} size={.53} solid /></>}
    {scene === 'data' && <><Tile x={89} y={70} size={.65} solid /><DataStack /></>}
    {scene === 'build' && <><Tile x={215} y={90} size={1.25} /><Tile x={154} y={64} size={1.25} solid /><Tile x={276} y={60} size={1.25} /><Tile x={215} y={29} size={1.25} solid /></>}
    {scene === 'routing' && <>
      <path d="M55 110h45l59-35h89l55-36m-71 36 74 44" strokeWidth="3" />
      <Tile x={80} y={85} size={.82} solid /><Tile x={294} y={31} size={.72} /><Tile x={300} y={103} size={.8} solid />
      <g transform="translate(149 29)"><rect x="7" y="7" width="86" height="86" rx="19" fill="var(--shade)" strokeWidth="2" />
        <rect width="86" height="86" rx="19" fill="var(--paper)" strokeWidth="2" />
        {mark === 'rabbit' ? <g strokeWidth="3"><rect x="18" y="24" width="50" height="38" rx="5" fill="var(--surface)" /><path d="m19 28 24 17 24-17" /></g>
          : <Mark x="20" y="20" size={46} strokeWidth={1.6} />}
      </g>
    </>}
  </svg>
}
