import { tokens, type AvatarProps } from '@fluentui/react-components';
import {
  BookSearchRegular,
  ClipboardTaskListLtrRegular,
  CompassNorthwestRegular,
  LightbulbRegular,
  OrganizationRegular,
  ScalesRegular,
  SparkleRegular,
  type FluentIcon,
} from '@fluentui/react-icons';
import type { Actor } from '../map/types';
import { strings } from '../strings';

export interface AgentLook {
  readonly id: string;
  readonly name: string;
  readonly role: string;
  readonly icon: FluentIcon;
  readonly avatarColor: AvatarProps['color'];
  /** For lines and borders. */
  readonly line: string;
  readonly tint: string;
  readonly text: string;
}

/** The team of README section 5.1. Build step 5 replaces this list by one from the API. */
export const agents: readonly AgentLook[] = [
  {
    id: 'facilitator',
    ...strings.agents.facilitator,
    icon: CompassNorthwestRegular,
    avatarColor: 'blue',
    line: tokens.colorPaletteBlueBorderActive,
    tint: tokens.colorPaletteBlueBackground2,
    text: tokens.colorPaletteBlueForeground2,
  },
  {
    id: 'explorer',
    ...strings.agents.explorer,
    icon: LightbulbRegular,
    avatarColor: 'teal',
    line: tokens.colorPaletteTealBorderActive,
    tint: tokens.colorPaletteTealBackground2,
    text: tokens.colorPaletteTealForeground2,
  },
  {
    id: 'researcher',
    ...strings.agents.researcher,
    icon: BookSearchRegular,
    avatarColor: 'purple',
    line: tokens.colorPalettePurpleBorderActive,
    tint: tokens.colorPalettePurpleBackground2,
    text: tokens.colorPalettePurpleForeground2,
  },
  {
    id: 'critic',
    ...strings.agents.critic,
    icon: ScalesRegular,
    avatarColor: 'cranberry',
    line: tokens.colorPaletteCranberryBorderActive,
    tint: tokens.colorPaletteCranberryBackground2,
    text: tokens.colorPaletteCranberryForeground2,
  },
  {
    id: 'structurer',
    ...strings.agents.structurer,
    icon: OrganizationRegular,
    avatarColor: 'brass',
    line: tokens.colorPaletteBrassBorderActive,
    tint: tokens.colorPaletteBrassBackground2,
    text: tokens.colorPaletteBrassForeground2,
  },
  {
    id: 'builder',
    ...strings.agents.builder,
    icon: ClipboardTaskListLtrRegular,
    avatarColor: 'forest',
    line: tokens.colorPaletteForestBorderActive,
    tint: tokens.colorPaletteForestBackground2,
    text: tokens.colorPaletteForestForeground2,
  },
];

/** Also works for an agent that this list does not know yet. */
export function lookOf(agent: Pick<Actor, 'id' | 'displayName'>): AgentLook {
  return (
    agents.find((item) => item.id === agent.id) ?? {
      id: agent.id,
      name: agent.displayName,
      role: '',
      icon: SparkleRegular,
      avatarColor: 'steel',
      line: tokens.colorPaletteSteelBorderActive,
      tint: tokens.colorPaletteSteelBackground2,
      text: tokens.colorPaletteSteelForeground2,
    }
  );
}
