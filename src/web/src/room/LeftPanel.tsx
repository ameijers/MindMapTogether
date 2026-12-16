import {
  Accordion,
  AccordionHeader,
  AccordionItem,
  AccordionPanel,
  makeStyles,
  tokens,
} from '@fluentui/react-components';
import {
  DocumentTextRegular,
  NotepadRegular,
  FilterRegular,
  TextBulletListTreeRegular,
} from '@fluentui/react-icons';
import { DocumentsPanel } from '../documents/DocumentsPanel';
import { strings } from '../strings';
import { BriefPanel } from './BriefPanel';
import { FilterPanel } from './FilterPanel';
import { Outline } from './Outline';

const useStyles = makeStyles({
  panel: {
    flexGrow: 1,
    overflowY: 'auto',
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalXS}`,
  },

  // The tree has its own spacing.
  flush: {
    marginLeft: 0,
    marginRight: 0,
  },
});

export function LeftPanel() {
  const styles = useStyles();
  return (
    <Accordion
      multiple
      collapsible
      defaultOpenItems={['brief', 'documents', 'outline']}
      className={styles.panel}
    >
      <AccordionItem value="brief">
        <AccordionHeader icon={<NotepadRegular />}>{strings.left.brief}</AccordionHeader>
        <AccordionPanel>
          <BriefPanel />
        </AccordionPanel>
      </AccordionItem>
      <AccordionItem value="documents">
        <AccordionHeader icon={<DocumentTextRegular />}>{strings.left.documents}</AccordionHeader>
        <AccordionPanel>
          <DocumentsPanel />
        </AccordionPanel>
      </AccordionItem>
      <AccordionItem value="outline">
        <AccordionHeader icon={<TextBulletListTreeRegular />}>
          {strings.left.outline}
        </AccordionHeader>
        <AccordionPanel className={styles.flush}>
          <Outline />
        </AccordionPanel>
      </AccordionItem>
      <AccordionItem value="filters">
        <AccordionHeader icon={<FilterRegular />}>{strings.left.filters}</AccordionHeader>
        <AccordionPanel>
          <FilterPanel />
        </AccordionPanel>
      </AccordionItem>
    </Accordion>
  );
}
