import { tokens } from '@fluentui/react-components';
import {
  CalendarLtrRegular,
  ChatRegular,
  CheckmarkRegular,
  ClockRegular,
  DocumentRegular,
  FireRegular,
  FlagRegular,
  HeartRegular,
  LeafOneRegular,
  LightbulbRegular,
  LocationRegular,
  LockClosedRegular,
  MoneyRegular,
  PeopleRegular,
  PersonRegular,
  PinRegular,
  QuestionRegular,
  RocketRegular,
  StarRegular,
  TargetRegular,
  ThumbDislikeRegular,
  ThumbLikeRegular,
  TrophyRegular,
  WarningRegular,
  type FluentIcon,
} from '@fluentui/react-icons';
import type { MapNode, NodeColor, NodeIcon, NodeStyle } from '../map/types';

/** Palette tokens per colour, so that they also work in dark mode. */
export interface ColorLook {
  /** The bar on the left and the swatch. */
  readonly line: string;
  /** The fill of the card. */
  readonly tint: string;
  /** The icon on the card. */
  readonly text: string;
}

export const colorLook: Readonly<Record<NodeColor, ColorLook>> = {
  Red: {
    line: tokens.colorPaletteRedBorderActive,
    tint: tokens.colorPaletteRedBackground2,
    text: tokens.colorPaletteRedForeground2,
  },
  Orange: {
    line: tokens.colorPaletteDarkOrangeBorderActive,
    tint: tokens.colorPaletteDarkOrangeBackground2,
    text: tokens.colorPaletteDarkOrangeForeground2,
  },
  Yellow: {
    // The usual yellow line can hardly be seen on a light card.
    line: tokens.colorPaletteYellowForeground1,
    tint: tokens.colorPaletteYellowBackground2,
    // Fluent's yellow text is too light for a name on a yellow frame (WCAG AA); this gold is not.
    text: tokens.colorPaletteMarigoldForeground2,
  },
  Green: {
    line: tokens.colorPaletteGreenBorderActive,
    tint: tokens.colorPaletteGreenBackground2,
    text: tokens.colorPaletteGreenForeground2,
  },
  Teal: {
    line: tokens.colorPaletteTealBorderActive,
    tint: tokens.colorPaletteTealBackground2,
    text: tokens.colorPaletteTealForeground2,
  },
  Blue: {
    line: tokens.colorPaletteBlueBorderActive,
    tint: tokens.colorPaletteBlueBackground2,
    text: tokens.colorPaletteBlueForeground2,
  },
  Purple: {
    line: tokens.colorPalettePurpleBorderActive,
    tint: tokens.colorPalettePurpleBackground2,
    text: tokens.colorPalettePurpleForeground2,
  },
  Pink: {
    line: tokens.colorPalettePinkBorderActive,
    tint: tokens.colorPalettePinkBackground2,
    text: tokens.colorPalettePinkForeground2,
  },
  Grey: {
    line: tokens.colorNeutralStrokeAccessible,
    tint: tokens.colorNeutralBackground3,
    text: tokens.colorNeutralForeground2,
  },
};

export const iconLook: Readonly<Record<NodeIcon, FluentIcon>> = {
  Star: StarRegular,
  Flag: FlagRegular,
  Heart: HeartRegular,
  Lightbulb: LightbulbRegular,
  Warning: WarningRegular,
  Question: QuestionRegular,
  Check: CheckmarkRegular,
  Clock: ClockRegular,
  Calendar: CalendarLtrRegular,
  Money: MoneyRegular,
  People: PeopleRegular,
  Person: PersonRegular,
  Location: LocationRegular,
  Target: TargetRegular,
  Rocket: RocketRegular,
  Lock: LockClosedRegular,
  Chat: ChatRegular,
  Document: DocumentRegular,
  Leaf: LeafOneRegular,
  Trophy: TrophyRegular,
  ThumbUp: ThumbLikeRegular,
  ThumbDown: ThumbDislikeRegular,
  Fire: FireRegular,
  Pin: PinRegular,
};

const noStyle: NodeStyle = { color: null, icon: null, shape: null };

/** The look of a node; older snapshots have none. */
export function styleOf(node: Pick<MapNode, 'style'>): NodeStyle {
  return node.style ?? noStyle;
}
