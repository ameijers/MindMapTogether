import {
  Accordion,
  AccordionHeader,
  AccordionItem,
  AccordionPanel,
  Caption1,
  makeStyles,
  tokens,
} from '@fluentui/react-components';
import {
  DocumentTextRegular,
  FilterRegular,
  TextBulletListTreeRegular,
} from '@fluentui/react-icons';
import { strings } from '../strings';
import { FilterPanel } from './FilterPanel';
import { Outline } from './Outline';

const useStyles = makeStyles({
  panel: {
    flexGrow: 1,
    overflowY: 'auto',
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalXS}`,
  },
  hint: {
    display: 'block',
    color: tokens.colorNeutralForeground3,
    paddingBottom: tokens.spacingVerticalS,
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
    <Accordion multiple collapsible defaultOpenItems={['outline']} className={styles.panel}>
      <AccordionItem value="documents">
        <AccordionHeader icon={<DocumentTextRegular />}>{strings.left.documents}</AccordionHeader>
        <AccordionPanel>
          <Caption1 className={styles.hint}>{strings.left.documentsHint}</Caption1>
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
