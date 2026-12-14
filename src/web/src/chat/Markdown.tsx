import { Link, makeStyles, tokens } from '@fluentui/react-components';
import { memo } from 'react';
import ReactMarkdown, { type Components } from 'react-markdown';
import remarkGfm from 'remark-gfm';
import { rehypeMentions, type Mentionable } from './mentions';

const useStyles = makeStyles({
  markdown: {
    overflowWrap: 'anywhere',
    '& p, & ul, & ol, & pre, & blockquote, & table': {
      marginTop: 0,
      marginBottom: tokens.spacingVerticalS,
    },
    '& > :last-child': { marginBottom: 0 },
    '& ul, & ol': { paddingLeft: '20px' },
    '& ul': { listStyleType: 'disc' },
    '& h1, & h2, & h3, & h4, & h5, & h6': {
      margin: `${tokens.spacingVerticalS} 0 ${tokens.spacingVerticalXS}`,
      fontSize: tokens.fontSizeBase300,
    },
    '& > :first-child': { marginTop: 0 },
    '& code': {
      padding: '1px 4px',
      borderRadius: tokens.borderRadiusSmall,
      backgroundColor: tokens.colorNeutralBackground3,
      fontFamily: tokens.fontFamilyMonospace,
      fontSize: tokens.fontSizeBase200,
    },
    '& pre': {
      padding: tokens.spacingHorizontalS,
      borderRadius: tokens.borderRadiusMedium,
      backgroundColor: tokens.colorNeutralBackground3,
      overflowX: 'auto',
    },
    '& pre code': { padding: 0, backgroundColor: 'transparent' },
    '& blockquote': {
      marginLeft: 0,
      marginRight: 0,
      paddingLeft: tokens.spacingHorizontalM,
      borderLeft: `3px solid ${tokens.colorNeutralStroke2}`,
      color: tokens.colorNeutralForeground2,
    },
    '& table': { display: 'block', overflowX: 'auto', borderCollapse: 'collapse' },
    '& th, & td': {
      padding: '4px 8px',
      border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
      textAlign: 'left',
    },
    '& [data-mention]': {
      color: tokens.colorBrandForeground1,
      fontWeight: tokens.fontWeightSemibold,
    },
  },
});

const components: Components = {
  a: ({ href, children }) => (
    <Link href={href} target="_blank" rel="noopener noreferrer nofollow" inline>
      {children}
    </Link>
  ),
};

interface MarkdownProps {
  readonly text: string;
  /** Whose names stand out when they are mentioned. */
  readonly people?: readonly Mentionable[];
}

const nobody: readonly Mentionable[] = [];

/**
 * Formatted text in a message or a document. It can come from anybody, so HTML stays plain text, and
 * images are left out: loading one would tell somebody else that it was read.
 */
export const Markdown = memo(function Markdown({ text, people = nobody }: MarkdownProps) {
  const styles = useStyles();
  return (
    <div className={styles.markdown}>
      <ReactMarkdown
        remarkPlugins={[remarkGfm]}
        rehypePlugins={[rehypeMentions(people)]}
        disallowedElements={['img']}
        components={components}
      >
        {text}
      </ReactMarkdown>
    </div>
  );
});
