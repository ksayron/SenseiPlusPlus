import robot from '../assets/robot-buddy.png'
import mentor from '../assets/sensei-mentor.png'

export function ProfileAvatar({ avatar }: { avatar?: string }) {
  const selected = avatar === 'mentor' ? mentor : avatar === 'robot' ? robot : null
  if (selected) return <img className="profile-avatar-image" src={selected} alt="" draggable={false} />
  return <svg className="profile-avatar-image" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
    <circle cx="12" cy="9" r="3" />
    <path d="M6 19v-1a6 5 0 0 1 12 0v1" />
  </svg>
}
