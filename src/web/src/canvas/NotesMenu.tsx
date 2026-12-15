import {
  Menu,
  MenuItemRadio,
  MenuList,
  MenuPopover,
  MenuTrigger,
  ToolbarButton,
  Tooltip,
} from '@fluentui/react-components';
import { NotepadFilled, NotepadRegular } from '@fluentui/react-icons';
import { useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { noteLengths } from './nodeInfo';

const group = 'notes';
const choices = ['off', ...noteLengths] as const;

/** A quick personal choice of how much of the notes the cards show: none, the first line or all. */
export function NotesMenu({ className }: { readonly className?: string }) {
  const { actions } = useRoom();
  const isShown = useUi((ui) => ui.nodeInfo.has('notes'));
  const length = useUi((ui) => ui.noteLength);
  const current = isShown ? length : 'off';
  return (
    <Menu
      checkedValues={{ [group]: [current] }}
      onCheckedValueChange={(_, { checkedItems }) => {
        const choice = choices.find((item) => checkedItems.includes(item));
        if (choice) {
          actions.setNotes(choice);
        }
      }}
    >
      <Tooltip content={strings.canvas.notes.label} relationship="label">
        <MenuTrigger disableButtonEnhancement>
          <ToolbarButton
            className={className}
            icon={isShown ? <NotepadFilled /> : <NotepadRegular />}
          />
        </MenuTrigger>
      </Tooltip>
      <MenuPopover>
        <MenuList>
          {choices.map((choice) => (
            <MenuItemRadio key={choice} name={group} value={choice}>
              {strings.canvas.notes[choice]}
            </MenuItemRadio>
          ))}
        </MenuList>
      </MenuPopover>
    </Menu>
  );
}
