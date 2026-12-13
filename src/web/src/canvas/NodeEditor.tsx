import { makeStyles, mergeClasses, tokens } from '@fluentui/react-components';
import { useRef, useState } from 'react';
import { limits } from '../map/types';
import { strings } from '../strings';

const useStyles = makeStyles({
  // The grid makes the text box as large as a hidden copy of its text.
  box: {
    display: 'grid',
    minWidth: '120px',
    '::after': {
      content: 'attr(data-text) " "',
      visibility: 'hidden',
      whiteSpace: 'pre-wrap',
      overflowWrap: 'anywhere',
      gridArea: '1 / 1',
    },
  },
  input: {
    gridArea: '1 / 1',
    width: '100%',
    padding: 0,
    margin: 0,
    border: 'none',
    outlineStyle: 'none',
    resize: 'none',
    overflow: 'hidden',
    overflowWrap: 'anywhere',
    font: 'inherit',
    color: 'inherit',
    textAlign: 'inherit',
    backgroundColor: 'transparent',
    '::placeholder': {
      color: tokens.colorNeutralForeground4,
    },
  },
});

interface NodeEditorProps {
  readonly text: string;
  readonly onSave: (text: string) => void;
  readonly onCancel: () => void;
  /** Tab: save, and go on with a node below this one. */
  readonly onSaveAndAddChild: (text: string) => void;
}

export function NodeEditor({ text, onSave, onCancel, onSaveAndAddChild }: NodeEditorProps) {
  const styles = useStyles();
  const [value, setValue] = useState(text);
  // Enter takes the text box away, which also makes it lose the focus.
  const isDone = useRef(false);

  function finish(how: () => void) {
    if (!isDone.current) {
      isDone.current = true;
      how();
    }
  }

  return (
    <div
      className={mergeClasses(styles.box, 'nodrag nopan')}
      data-text={value || strings.canvas.newNodePlaceholder}
    >
      <textarea
        autoFocus
        rows={1}
        className={styles.input}
        value={value}
        maxLength={limits.label}
        placeholder={strings.canvas.newNodePlaceholder}
        aria-label={strings.canvas.editLabel}
        onFocus={(event) => {
          event.currentTarget.select();
        }}
        onChange={(event) => {
          // A pasted line break would make it more than a label.
          setValue(event.currentTarget.value.replace(/\s*\n\s*/g, ' '));
        }}
        onBlur={() => {
          finish(() => {
            onSave(value);
          });
        }}
        onKeyDown={(event) => {
          event.stopPropagation();
          // Enter and Escape also belong to the keyboards that compose characters.
          if (event.nativeEvent.isComposing) {
            return;
          }
          if (event.key === 'Enter') {
            event.preventDefault();
            finish(() => {
              onSave(value);
            });
          } else if (event.key === 'Tab' && !event.shiftKey) {
            event.preventDefault();
            finish(() => {
              onSaveAndAddChild(value);
            });
          } else if (event.key === 'Escape') {
            event.preventDefault();
            finish(onCancel);
          }
        }}
      />
    </div>
  );
}
