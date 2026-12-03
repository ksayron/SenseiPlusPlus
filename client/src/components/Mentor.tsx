import mentor from '../assets/sensei-mentor.png'

/** Decorative product character; nearby text carries every instruction. */
export function Mentor({ className = '' }: { className?: string }) {
  return <img className={`sensei-mentor ${className}`} src={mentor} alt="" width={1280} height={1280} draggable={false} />
}
