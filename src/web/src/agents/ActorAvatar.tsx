import { Avatar, type AvatarProps } from '@fluentui/react-components';
import type { Actor } from '../map/types';
import { lookOf } from './agents';

interface ActorAvatarProps {
  readonly actor: Actor;
  readonly size?: AvatarProps['size'];
  readonly badge?: AvatarProps['badge'];
}

/** Agents have an icon in a square, people their initials in a circle. */
export function ActorAvatar({ actor, size = 28, badge }: ActorAvatarProps) {
  if (actor.kind === 'Agent') {
    const { icon: Icon, avatarColor, name } = lookOf(actor);
    return (
      <Avatar
        aria-label={name}
        color={avatarColor}
        icon={<Icon />}
        shape="square"
        size={size}
        badge={badge}
      />
    );
  }
  return (
    <Avatar
      aria-label={actor.displayName}
      name={actor.displayName}
      color="colorful"
      idForColor={actor.id}
      size={size}
      badge={badge}
    />
  );
}
