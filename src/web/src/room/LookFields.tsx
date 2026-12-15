import {
  ColorSwatch,
  Dropdown,
  EmptySwatch,
  Field,
  makeStyles,
  Option,
  SwatchPicker,
  tokens,
} from '@fluentui/react-components';
import { colorLook, iconLook, styleOf } from '../look/look';
import {
  nodeColors,
  nodeIcons,
  nodeShapes,
  type MapNode,
  type NodeColor,
  type NodeIcon,
  type NodeShape,
  type NodeStyle,
} from '../map/types';
import { strings } from '../strings';
import { useCanEdit, useRoom } from './RoomContext';

const none = 'none';

const useStyles = makeStyles({
  look: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  row: {
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
    columnGap: tokens.spacingHorizontalM,
  },
  dropdown: {
    minWidth: 0,
  },
  option: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
});

/** Colour, icon and shape of a node. Everyone sees the same; only people set it. */
export function LookFields({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const look = styleOf(node);

  function change(next: Partial<NodeStyle>) {
    actions.setStyle(node.id, { ...look, ...next });
  }

  return (
    <Field label={strings.look.title}>
      <div className={styles.look}>
        <SwatchPicker
          size="small"
          shape="rounded"
          layout="row"
          aria-label={strings.look.color}
          selectedValue={look.color ?? none}
          onSelectionChange={(_, { selectedValue }) => {
            if (canEdit) {
              change({ color: selectedValue === none ? null : (selectedValue as NodeColor) });
            }
          }}
        >
          <EmptySwatch value={none} aria-label={strings.look.none} disabled={!canEdit} />
          {nodeColors.map((color) => (
            <ColorSwatch
              key={color}
              value={color}
              color={colorLook[color].line}
              aria-label={strings.look.colorLabel(strings.look.colors[color])}
              disabled={!canEdit}
            />
          ))}
        </SwatchPicker>
        <div className={styles.row}>
          <Field label={strings.look.icon} size="small">
            <Dropdown
              className={styles.dropdown}
              size="small"
              disabled={!canEdit}
              value={look.icon ? strings.look.icons[look.icon] : strings.look.none}
              selectedOptions={[look.icon ?? none]}
              onOptionSelect={(_, { optionValue }) => {
                change({ icon: optionValue === none ? null : (optionValue as NodeIcon) });
              }}
            >
              <Option value={none}>{strings.look.none}</Option>
              {nodeIcons.map((icon) => {
                const Icon = iconLook[icon];
                return (
                  <Option key={icon} value={icon} text={strings.look.icons[icon]}>
                    <span className={styles.option}>
                      <Icon aria-hidden />
                      {strings.look.icons[icon]}
                    </span>
                  </Option>
                );
              })}
            </Dropdown>
          </Field>
          <Field label={strings.look.shape} size="small">
            <Dropdown
              className={styles.dropdown}
              size="small"
              disabled={!canEdit}
              value={strings.look.shapes[look.shape ?? 'Rounded']}
              selectedOptions={[look.shape ?? 'Rounded']}
              onOptionSelect={(_, { optionValue }) => {
                const shape = optionValue as NodeShape | undefined;
                change({ shape: !shape || shape === 'Rounded' ? null : shape });
              }}
            >
              {nodeShapes.map((shape) => (
                <Option key={shape} value={shape}>
                  {strings.look.shapes[shape]}
                </Option>
              ))}
            </Dropdown>
          </Field>
        </div>
      </div>
    </Field>
  );
}
