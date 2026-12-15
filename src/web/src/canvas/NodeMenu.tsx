import {
  Menu,
  MenuDivider,
  MenuItem,
  MenuItemRadio,
  MenuList,
  MenuPopover,
  MenuTrigger,
  type PositioningVirtualElement,
} from '@fluentui/react-components';
import {
  AddRegular,
  ArrowMaximizeRegular,
  ArrowMinimizeRegular,
  ChatRegular,
  CheckmarkRegular,
  ChevronDownRegular,
  ChevronRightRegular,
  DeleteRegular,
  DismissRegular,
  EditRegular,
  GroupRegular,
  InfoRegular,
  LinkDismissRegular,
  LinkRegular,
} from '@fluentui/react-icons';
import { useMemo } from 'react';
import { agentsOn, useAgents } from '../agents/agents';
import { activeLinks, childrenOf, findNode } from '../map/state';
import { groupOf } from '../map/structure';
import { nodeTypes, priorities, type MapNode } from '../map/types';
import { useCanEdit, useMapState, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { nodeLook } from './nodeLook';

/**
 * The right-click menu of a node (also Shift+F10 or the menu key): what can be done with it in
 * other places, together. Somebody who may only read gets what doesn't change the map.
 */
export function NodeMenu({ onClosed }: { readonly onClosed: () => void }) {
  const { actions } = useRoom();
  const menu = useUi((ui) => ui.nodeMenu);
  const state = useMapState();
  const node = menu ? findNode(state, menu.nodeId) : undefined;

  const target = useMemo<PositioningVirtualElement | null>(
    () =>
      menu && {
        getBoundingClientRect: () => new DOMRect(menu.x, menu.y, 0, 0),
      },
    [menu],
  );

  return (
    <Menu
      open={node !== undefined}
      onOpenChange={(_, { open }) => {
        if (!open) {
          actions.closeNodeMenu();
          onClosed();
        }
      }}
      positioning={{ target, position: 'below', align: 'start' }}
    >
      <MenuPopover>{node && <NodeMenuItems node={node} />}</MenuPopover>
    </Menu>
  );
}

function NodeMenuItems({ node }: { readonly node: MapNode }) {
  const { actions, info } = useRoom();
  const state = useMapState();
  const canEdit = useCanEdit();
  const agents = agentsOn(info, useAgents());
  const isFolded = useUi((ui) => ui.collapsed.has(node.id));
  const isFocused = useUi((ui) => ui.focusId !== null);

  const isRoot = node.id === state.rootNodeId;
  const isAccepted = node.status === 'Accepted';
  const hasChildren = childrenOf(state, node.id).length > 0;
  const links = activeLinks(state).filter(
    (link) => link.fromId === node.id || link.toId === node.id,
  ).length;
  const isGrouped = groupOf(state, node) !== undefined;

  if (canEdit && node.status === 'Proposed') {
    return (
      <MenuList aria-label={strings.nodeMenu.label(node.label)}>
        <MenuItem
          icon={<CheckmarkRegular />}
          onClick={() => {
            actions.accept(node.id);
          }}
        >
          {strings.nodeMenu.accept}
        </MenuItem>
        <MenuItem
          icon={<DismissRegular />}
          onClick={() => {
            actions.reject(node.id);
          }}
        >
          {strings.nodeMenu.reject}
        </MenuItem>
        <MenuDivider />
        <MenuItem
          icon={<InfoRegular />}
          secondaryContent="Ctrl+Enter"
          onClick={() => {
            actions.openDetails(node.id);
          }}
        >
          {strings.nodeMenu.details}
        </MenuItem>
      </MenuList>
    );
  }

  return (
    <MenuList aria-label={strings.nodeMenu.label(node.label)}>
      {canEdit && isAccepted && (
        <>
          <MenuItem
            icon={<AddRegular />}
            secondaryContent="Tab"
            onClick={() => {
              actions.addChild(node.id);
            }}
          >
            {strings.nodeMenu.addChild}
          </MenuItem>
          {!isRoot && (
            <MenuItem
              secondaryContent="Enter"
              onClick={() => {
                actions.addSibling(node.id);
              }}
            >
              {strings.nodeMenu.addSibling}
            </MenuItem>
          )}
          <MenuItem
            icon={<EditRegular />}
            secondaryContent="F2"
            onClick={() => {
              actions.edit(node.id);
            }}
          >
            {strings.nodeMenu.edit}
          </MenuItem>
        </>
      )}
      <MenuItem
        icon={<InfoRegular />}
        secondaryContent="Ctrl+Enter"
        onClick={() => {
          actions.openDetails(node.id);
        }}
      >
        {strings.nodeMenu.details}
      </MenuItem>
      {canEdit && agents.length > 0 && (
        <Menu>
          <MenuTrigger disableButtonEnhancement>
            <MenuItem icon={<ChatRegular />}>{strings.nodeMenu.ask}</MenuItem>
          </MenuTrigger>
          <MenuPopover>
            <MenuList>
              {agents.map((agent) => (
                <MenuItem
                  key={agent.id}
                  secondaryContent={agent.role}
                  onClick={() => {
                    actions.askAbout(node.id, agent.name, strings.details.askAbout(node.label));
                  }}
                >
                  {agent.name}
                </MenuItem>
              ))}
            </MenuList>
          </MenuPopover>
        </Menu>
      )}

      <MenuDivider />
      {hasChildren && (
        <MenuItem
          icon={isFolded ? <ChevronRightRegular /> : <ChevronDownRegular />}
          secondaryContent="Space"
          onClick={() => {
            actions.toggleCollapsed(node.id);
          }}
        >
          {isFolded ? strings.nodeMenu.unfold : strings.nodeMenu.fold}
        </MenuItem>
      )}
      {(isFocused || !isRoot) && (
        <MenuItem
          icon={isFocused ? <ArrowMaximizeRegular /> : <ArrowMinimizeRegular />}
          onClick={actions.toggleFocus}
        >
          {isFocused ? strings.canvas.leaveFocus : strings.canvas.focus}
        </MenuItem>
      )}

      {canEdit && isAccepted && !isRoot && (
        <>
          <MenuDivider />
          <Menu
            checkedValues={{ type: [node.type] }}
            onCheckedValueChange={(_, { checkedItems }) => {
              const type = nodeTypes.find((item) => checkedItems.includes(item));
              if (type && type !== node.type) {
                actions.setType(node.id, type);
              }
            }}
          >
            <MenuTrigger disableButtonEnhancement>
              <MenuItem>{strings.nodeMenu.type}</MenuItem>
            </MenuTrigger>
            <MenuPopover>
              <MenuList>
                {nodeTypes.map((type) => {
                  const Icon = nodeLook[type].icon;
                  return (
                    <MenuItemRadio key={type} name="type" value={type} icon={<Icon />}>
                      {strings.nodeTypes[type]}
                    </MenuItemRadio>
                  );
                })}
              </MenuList>
            </MenuPopover>
          </Menu>
          <Menu
            checkedValues={{ priority: [node.priority ?? 'none'] }}
            onCheckedValueChange={(_, { checkedItems }) => {
              const priority = priorities.find((item) => checkedItems.includes(item)) ?? null;
              if (priority !== node.priority) {
                actions.setPriority(node.id, priority);
              }
            }}
          >
            <MenuTrigger disableButtonEnhancement>
              <MenuItem>{strings.nodeMenu.priority}</MenuItem>
            </MenuTrigger>
            <MenuPopover>
              <MenuList>
                <MenuItemRadio name="priority" value="none">
                  {strings.nodeMenu.noPriority}
                </MenuItemRadio>
                {priorities.map((priority) => (
                  <MenuItemRadio key={priority} name="priority" value={priority}>
                    {strings.priorities[priority]}
                  </MenuItemRadio>
                ))}
              </MenuList>
            </MenuPopover>
          </Menu>
          <MenuItem
            icon={<GroupRegular />}
            secondaryContent="Ctrl+G"
            onClick={() => {
              actions.makeGroup(node.id);
            }}
          >
            {isGrouped ? strings.nodeMenu.openGroup : strings.nodeMenu.group}
          </MenuItem>
        </>
      )}

      {canEdit && isAccepted && (
        <>
          <MenuDivider />
          <MenuItem
            icon={<LinkRegular />}
            onClick={() => {
              actions.linkFrom(node.id);
            }}
          >
            {strings.nodeMenu.link}
          </MenuItem>
          {links > 0 && (
            <MenuItem
              icon={<LinkDismissRegular />}
              onClick={() => {
                actions.removeLinks(node.id);
              }}
            >
              {strings.nodeMenu.removeLinks(links)}
            </MenuItem>
          )}
          {!isRoot && (
            <MenuItem icon={<DeleteRegular />} secondaryContent="Delete" onClick={actions.remove}>
              {strings.nodeMenu.delete}
            </MenuItem>
          )}
        </>
      )}
    </MenuList>
  );
}
