import { CounterBadge, makeStyles, Tab, TabList, tokens } from '@fluentui/react-components';
import { FlagCheckeredRegular, HistoryRegular } from '@fluentui/react-icons';
import { ChatPanel } from '../chat/ChatPanel';
import { Placeholder } from '../common/Placeholder';
import { findNode } from '../map/state';
import { strings } from '../strings';
import { openSuggestions } from '../suggestions/suggestions';
import { SuggestionsPanel } from '../suggestions/SuggestionsPanel';
import { NodeDetails } from './NodeDetails';
import { useMapState, useRoom, useUi } from './RoomContext';
import type { RightTab } from './uiStore';

const useStyles = makeStyles({
  tabs: {
    flexShrink: 0,
    padding: `0 ${tokens.spacingHorizontalXS}`,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  content: {
    flexGrow: 1,
    minHeight: 0,
    display: 'flex',
    flexDirection: 'column',
  },
  count: {
    marginLeft: tokens.spacingHorizontalXS,
  },
});

export function RightPanel() {
  const styles = useStyles();
  const { actions } = useRoom();
  const state = useMapState();
  const tab = useUi((ui) => ui.rightTab);
  const detailsNodeId = useUi((ui) => ui.detailsNodeId);
  const detailsNode = detailsNodeId === null ? undefined : findNode(state, detailsNodeId);
  const count = openSuggestions(state).length;

  if (detailsNode) {
    return <NodeDetails key={detailsNode.id} node={detailsNode} />;
  }
  return (
    <>
      <TabList
        className={styles.tabs}
        size="small"
        selectedValue={tab}
        onTabSelect={(_, { value }) => {
          actions.showTab(value as RightTab);
        }}
      >
        <Tab value="chat">{strings.room.tabs.chat}</Tab>
        <Tab value="outcome">{strings.room.tabs.outcome}</Tab>
        <Tab value="suggestions">
          {strings.room.tabs.suggestions}
          {count > 0 && (
            <CounterBadge
              className={styles.count}
              count={count}
              size="small"
              color="brand"
              aria-label={strings.room.suggestionCount(count)}
            />
          )}
        </Tab>
        <Tab value="activity">{strings.room.tabs.activity}</Tab>
      </TabList>
      <div className={styles.content} role="tabpanel" aria-label={strings.room.tabs[tab]}>
        {tab === 'chat' && <ChatPanel />}
        {tab === 'outcome' && (
          <Placeholder
            icon={FlagCheckeredRegular}
            title={strings.room.outcomePlaceholder}
            text={strings.room.outcomeHint}
          />
        )}
        {tab === 'suggestions' && <SuggestionsPanel />}
        {tab === 'activity' && (
          <Placeholder
            icon={HistoryRegular}
            title={strings.room.activityPlaceholder}
            text={strings.room.activityHint}
          />
        )}
      </div>
    </>
  );
}
