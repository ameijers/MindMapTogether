import { Button } from '@fluentui/react-components';
import { strings } from '../strings';
import { Splash } from './Splash';

/** For an error that nothing else has handled. */
export function ErrorPage() {
  return (
    <Splash text={strings.common.failed}>
      <Button
        appearance="primary"
        onClick={() => {
          window.location.reload();
        }}
      >
        {strings.common.tryAgain}
      </Button>
    </Splash>
  );
}

export function LoadingPage() {
  return <Splash text={strings.common.loading} />;
}
