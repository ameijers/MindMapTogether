import {
  Button,
  Input,
  makeStyles,
  mergeClasses,
  shorthands,
  Text,
  ToggleButton,
  tokens,
} from '@fluentui/react-components';
import { useId, useState } from 'react';
import type { HumanQuestion } from '../map/types';
import { useCanEdit, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { useTypingSignal } from './useTypingSignal';

const maxAnswerLength = 500;

const useStyles = makeStyles({
  questions: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
    marginTop: tokens.spacingVerticalS,
  },
  question: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
  },
  options: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalXS,
  },
  option: {
    minWidth: 0,
    fontWeight: tokens.fontWeightRegular,
  },
  chosen: {
    ...shorthands.borderColor(tokens.colorBrandStroke1),
    backgroundColor: tokens.colorBrandBackground2,
    color: tokens.colorBrandForeground2,
    ':hover': {
      ...shorthands.borderColor(tokens.colorBrandStroke1),
      backgroundColor: tokens.colorBrandBackground2Hover,
      color: tokens.colorBrandForeground2,
    },
  },
  send: {
    alignSelf: 'flex-start',
  },
  list: {
    margin: `${tokens.spacingVerticalXS} 0 0`,
    paddingLeft: tokens.spacingHorizontalXL,
  },
});

interface QuestionsProps {
  readonly questions: readonly HumanQuestion[];
  readonly isWaiting: boolean;
}

/** The questions of an agent. They are answered together, so that it reacts to all answers at once. */
export function Questions({ questions, isWaiting }: QuestionsProps) {
  const styles = useStyles();
  const canEdit = useCanEdit();
  return isWaiting && canEdit ? (
    <QuestionForm questions={questions} />
  ) : (
    <ol className={styles.list} aria-label={strings.chat.questions}>
      {questions.map(({ text }, index) => (
        <li key={index}>{text}</li>
      ))}
    </ol>
  );
}

function QuestionForm({ questions }: { readonly questions: readonly HumanQuestion[] }) {
  const styles = useStyles();
  const { chat } = useRoom();
  const signalTyping = useTypingSignal();
  const id = useId();
  const [answers, setAnswers] = useState<readonly string[]>(() => questions.map(() => ''));
  const answered = questions.flatMap((question, index) => {
    const answer = answers[index]?.trim() ?? '';
    return answer === '' ? [] : [{ question: question.text, answer }];
  });

  function change(changed: number, answer: string) {
    setAnswers(answers.map((old, index) => (index === changed ? answer : old)));
  }

  function send() {
    const [first] = answered;
    if (!first) {
      return;
    }
    chat.send({
      content:
        questions.length === 1
          ? first.answer
          : answered.map(({ question, answer }) => `- ${question} **${answer}**`).join('\n'),
      mentions: [],
      linkedNodeIds: [],
    });
    signalTyping(false);
  }

  return (
    <form
      className={styles.questions}
      aria-label={strings.chat.questions}
      onSubmit={(event) => {
        event.preventDefault();
        send();
      }}
    >
      {questions.map(({ text, options }, index) => {
        const labelId = `${id}-${String(index)}`;
        const answer = answers[index] ?? '';
        return (
          <div key={index} className={styles.question}>
            <Text id={labelId} weight="semibold">
              {text}
            </Text>
            {options.length > 0 && (
              <div className={styles.options} role="group" aria-labelledby={labelId}>
                {options.map((option) => (
                  <ToggleButton
                    key={option}
                    className={mergeClasses(styles.option, answer === option && styles.chosen)}
                    size="small"
                    shape="circular"
                    checked={answer === option}
                    onClick={() => {
                      change(index, answer === option ? '' : option);
                    }}
                  >
                    {option}
                  </ToggleButton>
                ))}
              </div>
            )}
            <Input
              size="small"
              value={answer}
              maxLength={maxAnswerLength}
              placeholder={strings.chat.yourAnswer}
              aria-labelledby={labelId}
              onChange={(_, { value }) => {
                change(index, value);
                signalTyping(value !== '');
              }}
            />
          </div>
        );
      })}
      <Button
        className={styles.send}
        type="submit"
        size="small"
        appearance="primary"
        disabledFocusable={answered.length === 0}
      >
        {strings.chat.sendAnswers(questions.length)}
      </Button>
    </form>
  );
}
