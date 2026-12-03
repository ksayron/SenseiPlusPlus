import robot from '../assets/robot-buddy.png'
import mentor from '../assets/sensei-mentor.png'

export function ProfileAvatar({ avatar = 'robot' }: { avatar?: string }) {
  return <img className="profile-avatar-image" src={avatar === 'mentor' ? mentor : robot} alt="" draggable={false} />
}
