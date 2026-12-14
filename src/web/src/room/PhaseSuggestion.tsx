import { Button, MessageBar, MessageBarActions, MessageBarBody } from '@fluentui/react-components';
import { strings } from '../strings';
import { openPhaseSuggestions } from '../suggestions/suggestions';
import { useCanEdit, useMapState, useRoom } from './RoomContext';

/**
 * The advice of an agent to go to another phase. It changes the way of working for everybody, so it
 * has its own place and is not part of "accept all".
 */
export function PhaseSuggestion() {
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const suggestions = openPhaseSuggestions(useMapState());
  const latest = suggestions.at(-1);
  if (!latest) {
    return null;
  }

  const { name, goal } = strings.phases[latest.phase];
  return (
    <MessageBar intent="info" shape="square">
      <MessageBarBody>
        {strings.room.phaseSuggestion(latest.agent.displayName, name, goal)}
      </MessageBarBody>
      {canEdit && (
        <MessageBarActions>
          <Button
            appearance="primary"
            onClick={() => {
              actions.accept(latest.id);
            }}
          >
            {strings.room.goToPhase(name)}
          </Button>
          <Button
            onClick={() => {
              for (const { id } of suggestions) {
                actions.reject(id);
              }
            }}
          >
            {strings.room.notNow}
          </Button>
        </MessageBarActions>
      )}
    </MessageBar>
  );
}
