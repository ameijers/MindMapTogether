import {
  Button,
  Caption1,
  Checkbox,
  ColorSwatch,
  Field,
  Input,
  Label,
  makeStyles,
  SwatchPicker,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { DeleteRegular, DismissRegular, GroupRegular } from '@fluentui/react-icons';
import { useState } from 'react';
import { colorLook } from '../look/look';
import { childrenOf, findNode } from '../map/state';
import { extraParentNodesOf, groupOf, maxGroupMembers } from '../map/structure';
import { limits, nodeColors, type MapNode, type NodeColor, type NodeGroup } from '../map/types';
import { strings } from '../strings';
import { useCanEdit, useMapState, useRoom } from './RoomContext';

const useStyles = makeStyles({
  group: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  members: {
    display: 'flex',
    flexDirection: 'column',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  actions: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXXS,
  },
  parent: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
  parentLabel: {
    flexGrow: 1,
    minWidth: 0,
    overflowWrap: 'anywhere',
  },
});

/** The group that a node is in, or a button to start one. Only people make groups. */
export function GroupFields({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const state = useMapState();
  const group = groupOf(state, node);
  const parentId = node.parentId;

  if (parentId === null) {
    return null;
  }
  if (!group) {
    return (
      <Field label={strings.groups.title} hint={canEdit ? strings.groups.makeHint : undefined}>
        <div className={styles.actions}>
          <Button
            icon={<GroupRegular />}
            disabled={!canEdit}
            onClick={() => {
              actions.makeGroup(node.id);
            }}
          >
            {strings.groups.make}
          </Button>
          <Caption1 className={styles.muted}>{strings.groups.shortcut}</Caption1>
        </div>
      </Field>
    );
  }

  const siblings = childrenOf(state, parentId).filter((item) => item.status === 'Accepted');
  const titleId = `group-title-${group.id}`;
  const membersId = `group-members-${group.id}`;
  function change(next: Partial<NodeGroup>) {
    if (group && parentId !== null) {
      actions.setGroup(parentId, { ...group, ...next });
    }
  }

  // Not inside a Field: the checkboxes would all take the name of the field.
  return (
    <section className={styles.group} aria-labelledby={titleId}>
      <Label id={titleId}>{strings.groups.title}</Label>
      <div className={styles.group}>
        {/* A new name from somebody else replaces what is in the box. */}
        <GroupName
          key={group.label}
          group={group}
          onChange={(label) => {
            change({ label });
          }}
        />
        <SwatchPicker
          size="small"
          shape="rounded"
          layout="row"
          aria-label={strings.groups.color}
          selectedValue={group.color}
          onSelectionChange={(_, { selectedValue }) => {
            if (canEdit) {
              change({ color: selectedValue as NodeColor });
            }
          }}
        >
          {nodeColors.map((color) => (
            <ColorSwatch
              key={color}
              value={color}
              color={colorLook[color].line}
              aria-label={strings.groups.colorLabel(strings.look.colors[color])}
              disabled={!canEdit}
            />
          ))}
        </SwatchPicker>
        <div role="group" aria-labelledby={membersId} className={styles.members}>
          <Label id={membersId} size="small">
            {strings.groups.members}
          </Label>
          {siblings.map((sibling) => {
            const isMember = group.nodeIds.includes(sibling.id);
            const isLast = isMember && group.nodeIds.length === 1;
            const isFull = !isMember && group.nodeIds.length >= maxGroupMembers;
            return (
              <Checkbox
                key={sibling.id}
                label={sibling.label}
                checked={isMember}
                disabled={!canEdit || isLast || isFull}
                onChange={(_, { checked }) => {
                  change({
                    nodeIds: checked
                      ? [...group.nodeIds, sibling.id]
                      : group.nodeIds.filter((id) => id !== sibling.id),
                  });
                }}
              />
            );
          })}
        </div>
        {canEdit && (
          <div className={styles.actions}>
            <Button
              size="small"
              icon={<DeleteRegular />}
              onClick={() => {
                actions.deleteGroup(parentId, group.id);
              }}
            >
              {strings.groups.remove}
            </Button>
            <Caption1 className={styles.muted}>{strings.groups.removeHint}</Caption1>
          </div>
        )}
      </div>
    </section>
  );
}

function GroupName({
  group,
  onChange,
}: {
  readonly group: NodeGroup;
  readonly onChange: (label: string) => void;
}) {
  const canEdit = useCanEdit();
  const [label, setLabel] = useState(group.label);
  return (
    <Field label={strings.groups.name} size="small">
      <Input
        size="small"
        value={label}
        maxLength={limits.label}
        disabled={!canEdit}
        onChange={(_, { value }) => {
          setLabel(value);
        }}
        onBlur={() => {
          if (label.trim() && label.trim() !== group.label) {
            onChange(label.trim());
          } else {
            setLabel(group.label);
          }
        }}
        onKeyDown={(event) => {
          if (event.key === 'Enter') {
            event.currentTarget.blur();
          }
        }}
      />
    </Field>
  );
}

/** The other nodes that a node is also under, besides its own place. */
export function AlsoUnderFields({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const state = useMapState();
  const parents = extraParentNodesOf(state, node);
  if (node.parentId === null || !findNode(state, node.parentId)) {
    return null;
  }

  return (
    <Field label={strings.alsoUnder.title} hint={canEdit ? strings.alsoUnder.hint : undefined}>
      {parents.length === 0 ? (
        <Caption1 className={styles.muted}>{strings.alsoUnder.none}</Caption1>
      ) : (
        <ul className={styles.list}>
          {parents.map((parent) => (
            <li key={parent.id} className={styles.parent}>
              <Button
                size="small"
                appearance="transparent"
                className={styles.parentLabel}
                onClick={() => {
                  actions.select(parent.id);
                }}
              >
                {parent.label}
              </Button>
              {canEdit && (
                <Tooltip content={strings.alsoUnder.remove(parent.label)} relationship="label">
                  <Button
                    size="small"
                    appearance="subtle"
                    icon={<DismissRegular />}
                    onClick={() => {
                      actions.removeParent(node.id, parent.id);
                    }}
                  />
                </Tooltip>
              )}
            </li>
          ))}
        </ul>
      )}
    </Field>
  );
}
