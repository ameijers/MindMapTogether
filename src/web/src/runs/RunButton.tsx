import { ToolbarButton, Tooltip } from '@fluentui/react-components';
import { SparkleRegular } from '@fluentui/react-icons';
import { useState } from 'react';
import { agentsOn, useAgents } from '../agents/agents';
import { useLive, useRoom } from '../room/RoomContext';
import { runningOn } from '../room/session';
import { strings } from '../strings';
import { RunDialog } from './RunDialog';

interface RunButtonProps {
  readonly className: string;
  readonly textClassName: string;
}

/** "Let the team work" in the bar below the map. */
export function RunButton({ className, textClassName }: RunButtonProps) {
  const { info } = useRoom();
  const [isOpen, setIsOpen] = useState(false);
  const isRunning = useLive((live) => runningOn(live) !== null);
  const isConnected = useLive((live) => live.status === 'connected');
  const hasTeam = agentsOn(info, useAgents()).length > 0;
  const hint = isRunning
    ? strings.runs.alreadyWorking
    : !hasTeam
      ? strings.runs.noTeam
      : strings.runs.hint;

  return (
    <>
      <Tooltip content={hint} relationship="description">
        <ToolbarButton
          className={className}
          aria-label={strings.canvas.autopilot}
          icon={<SparkleRegular />}
          disabledFocusable={isRunning || !hasTeam || !isConnected}
          onClick={() => {
            setIsOpen(true);
          }}
        >
          <span className={textClassName}>{strings.canvas.autopilot}</span>
        </ToolbarButton>
      </Tooltip>
      <RunDialog
        isOpen={isOpen}
        onClose={() => {
          setIsOpen(false);
        }}
      />
    </>
  );
}
