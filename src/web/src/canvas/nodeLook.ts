import { tokens } from '@fluentui/react-components';
import {
  CheckmarkCircleRegular,
  DocumentTextRegular,
  LightbulbRegular,
  QuestionCircleRegular,
  TaskListSquareLtrRegular,
  WarningRegular,
  type FluentIcon,
} from '@fluentui/react-icons';
import type { NodeType } from '../map/types';

interface NodeLook {
  readonly icon: FluentIcon;
  readonly color: string;
  /** For the edge of a card, when that should be quieter than the icon. */
  readonly line?: string;
}

/** How each type of node can be recognised: an icon, and a colour for its edge. */
export const nodeLook: Record<NodeType, NodeLook> = {
  Idea: {
    icon: LightbulbRegular,
    color: tokens.colorNeutralForeground3,
    line: tokens.colorNeutralStroke1Pressed,
  },
  Question: { icon: QuestionCircleRegular, color: tokens.colorPaletteRoyalBlueBorderActive },
  Risk: { icon: WarningRegular, color: tokens.colorPaletteDarkOrangeBorderActive },
  Evidence: { icon: DocumentTextRegular, color: tokens.colorPaletteGrapeBorderActive },
  Decision: { icon: CheckmarkCircleRegular, color: tokens.colorPaletteGreenBorderActive },
  // The darker gold: the usual one is too light on a light card.
  Action: { icon: TaskListSquareLtrRegular, color: tokens.colorPaletteMarigoldForeground2 },
};
