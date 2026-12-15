import {
  Button,
  makeStyles,
  MessageBar,
  MessageBarBody,
  Subtitle1,
  Text,
  tokens,
} from '@fluentui/react-components';
import { ArrowUndoRegular } from '@fluentui/react-icons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useBackend } from '../api/backend';
import { timeAgo } from '../common/time';
import { strings } from '../strings';

const useStyles = makeStyles({
  section: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  list: {
    display: 'flex',
    flexDirection: 'column',
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    backgroundColor: tokens.colorNeutralBackground1,
    borderRadius: tokens.borderRadiusXLarge,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  row: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalM,
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalL}`,
    ':not(:last-child)': {
      borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    },
  },
  text: {
    display: 'flex',
    flexDirection: 'column',
    flexGrow: 1,
    minWidth: 0,
  },
  title: {
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
});

const deletedMapsKey = ['maps', 'deleted'] as const;

/** Maps that their owner deleted and can bring back for 30 days. Hidden when there are none. */
export function DeletedMaps() {
  const styles = useStyles();
  const { api } = useBackend();
  const queryClient = useQueryClient();
  const { data: deleted } = useQuery({
    queryKey: deletedMapsKey,
    queryFn: () => api.listDeletedMaps(),
  });
  const restore = useMutation({
    mutationFn: (mapId: string) => api.restoreMap(mapId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['maps'] }),
  });

  if (!deleted || deleted.length === 0) {
    return null;
  }
  return (
    <section className={styles.section} aria-labelledby="deleted-maps">
      <Subtitle1 as="h2" id="deleted-maps">
        {strings.maps.deleted}
      </Subtitle1>
      <Text>{strings.maps.deletedHint}</Text>
      {restore.isError && (
        <MessageBar intent="error">
          <MessageBarBody>{strings.maps.restoreFailed}</MessageBarBody>
        </MessageBar>
      )}
      <ul className={styles.list}>
        {deleted.map(({ map, deletedAt }) => (
          <li key={map.id} className={styles.row}>
            <div className={styles.text}>
              <Text weight="semibold" className={styles.title}>
                {map.title}
              </Text>
              <Text size={200}>{strings.maps.deletedWhen(timeAgo(deletedAt))}</Text>
            </div>
            <Button
              icon={<ArrowUndoRegular />}
              disabledFocusable={restore.isPending}
              aria-label={strings.maps.restoreLabel(map.title)}
              onClick={() => {
                restore.mutate(map.id);
              }}
            >
              {strings.maps.restore}
            </Button>
          </li>
        ))}
      </ul>
    </section>
  );
}
