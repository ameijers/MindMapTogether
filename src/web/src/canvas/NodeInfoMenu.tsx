import {
  Menu,
  MenuDivider,
  MenuGroup,
  MenuGroupHeader,
  MenuItem,
  MenuItemCheckbox,
  MenuList,
  MenuPopover,
  MenuTrigger,
  mergeClasses,
  ToolbarButton,
  Tooltip,
} from '@fluentui/react-components';
import { EyeRegular } from '@fluentui/react-icons';
import { useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { isSameInfo, nodeInfoItems, nodeInfoPresets, type NodeInfoItem } from './nodeInfo';

const group = 'shown';

/** A personal choice of what node cards show besides their label. */
export function NodeInfoMenu({ className }: { readonly className?: string }) {
  const { actions } = useRoom();
  const info = useUi((ui) => ui.nodeInfo);
  return (
    <Menu
      checkedValues={{ [group]: [...info] }}
      onCheckedValueChange={(_, { checkedItems }) => {
        actions.setNodeInfo(new Set(nodeInfoItems.filter((item) => checkedItems.includes(item))));
      }}
    >
      <Tooltip content={strings.canvas.nodeInfo} relationship="label">
        <MenuTrigger disableButtonEnhancement>
          <ToolbarButton className={mergeClasses(className)} icon={<EyeRegular />} />
        </MenuTrigger>
      </Tooltip>
      <MenuPopover>
        <MenuList>
          <MenuGroup>
            <MenuGroupHeader>{strings.canvas.nodeInfo}</MenuGroupHeader>
            {nodeInfoItems.map((item: NodeInfoItem) => (
              <MenuItemCheckbox key={item} name={group} value={item}>
                {strings.canvas.nodeInfoItems[item]}
              </MenuItemCheckbox>
            ))}
          </MenuGroup>
          <MenuDivider />
          {(['compact', 'detailed'] as const).map((preset) => (
            <MenuItem
              key={preset}
              disabled={isSameInfo(info, nodeInfoPresets[preset])}
              onClick={() => {
                actions.setNodeInfo(nodeInfoPresets[preset]);
              }}
            >
              {strings.canvas.nodeInfoPresets[preset]}
            </MenuItem>
          ))}
        </MenuList>
      </MenuPopover>
    </Menu>
  );
}
