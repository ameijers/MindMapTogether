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
import { createContext, use } from 'react';
import type { Actor, MapInfo } from '../map/types';

/** An agent that can be used now. Which ones there are is configured on the server. */
export interface AgentInfo {
  readonly id: string;
  readonly name: string;
  readonly role: string;
  /** One of the names in "colors" below. */
  readonly color: string;
}

interface AgentColors {
  readonly avatarColor: AvatarProps['color'];
  /** For lines and borders. */
  readonly line: string;
  readonly tint: string;
  readonly text: string;
}

export interface AgentLook extends AgentColors {
  readonly icon: FluentIcon;
}

const otherColors: AgentColors = {
  avatarColor: 'steel',
  line: tokens.colorPaletteSteelBorderActive,
  tint: tokens.colorPaletteSteelBackground2,
  text: tokens.colorPaletteSteelForeground2,
};

const colors = new Map<string, AgentColors>([
  [
    'blue',
    {
      avatarColor: 'blue',
      line: tokens.colorPaletteBlueBorderActive,
      tint: tokens.colorPaletteBlueBackground2,
      text: tokens.colorPaletteBlueForeground2,
    },
  ],
  [
    'teal',
    {
      avatarColor: 'teal',
      line: tokens.colorPaletteTealBorderActive,
      tint: tokens.colorPaletteTealBackground2,
      text: tokens.colorPaletteTealForeground2,
    },
  ],
  [
    'purple',
    {
      avatarColor: 'purple',
      line: tokens.colorPalettePurpleBorderActive,
      tint: tokens.colorPalettePurpleBackground2,
      text: tokens.colorPalettePurpleForeground2,
    },
  ],
  [
    'cranberry',
    {
      avatarColor: 'cranberry',
      line: tokens.colorPaletteCranberryBorderActive,
      tint: tokens.colorPaletteCranberryBackground2,
      text: tokens.colorPaletteCranberryForeground2,
    },
  ],
  [
    'brass',
    {
      avatarColor: 'brass',
      line: tokens.colorPaletteBrassBorderActive,
      tint: tokens.colorPaletteBrassBackground2,
      text: tokens.colorPaletteBrassForeground2,
    },
  ],
  [
    'forest',
    {
      avatarColor: 'forest',
      line: tokens.colorPaletteForestBorderActive,
      tint: tokens.colorPaletteForestBackground2,
      text: tokens.colorPaletteForestForeground2,
    },
  ],
]);

/** An agent without an icon of its own gets a general one. */
const icons = new Map<string, FluentIcon>([
  ['facilitator', CompassNorthwestRegular],
  ['explorer', LightbulbRegular],
  ['researcher', BookSearchRegular],
  ['critic', ScalesRegular],
  ['structurer', OrganizationRegular],
  ['builder', ClipboardTaskListLtrRegular],
]);

/** The agents of this app; empty as long as they are not known, or when the server has no models. */
export const AgentsContext = createContext<readonly AgentInfo[]>([]);

export function useAgents(): readonly AgentInfo[] {
  return use(AgentsContext);
}

/** Also works for an agent that does not exist any more, but has left something on the map. */
export function useLookOf(): (agent: Pick<Actor, 'id'>) => AgentLook {
  const agents = useAgents();
  return ({ id }) => ({
    icon: icons.get(id) ?? SparkleRegular,
    ...(colors.get(agents.find((agent) => agent.id === id)?.color ?? '') ?? otherColors),
  });
}

/** The agents that take part in this map. */
export function agentsOn(info: MapInfo, agents: readonly AgentInfo[]): readonly AgentInfo[] {
  const enabled = new Set(info.settings.enabledAgents);
  return agents.filter((agent) => enabled.has(agent.id));
}
