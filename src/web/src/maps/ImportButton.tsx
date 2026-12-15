import { Button, Spinner, Tooltip } from '@fluentui/react-components';
import { ArrowImportRegular } from '@fluentui/react-icons';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import { useBackend } from '../api/backend';
import { ApiError } from '../api/httpApi';
import { strings } from '../strings';

interface ImportButtonProps {
  /** Null when it worked or when somebody starts again. */
  readonly onError: (error: string | null) => void;
}

/** Starts a new map from a map file that was exported before, and opens it. */
export function ImportButton({ onError }: ImportButtonProps) {
  const { api } = useBackend();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const input = useRef<HTMLInputElement>(null);
  const [isBusy, setIsBusy] = useState(false);

  async function importFile(file: File) {
    setIsBusy(true);
    onError(null);
    try {
      const map = await api.importMap(file);
      await queryClient.invalidateQueries({ queryKey: ['maps'] });
      await navigate(`/maps/${encodeURIComponent(map.id)}`);
    } catch (error) {
      onError(
        error instanceof ApiError && error.status < 500
          ? strings.exports.importFailed(error.message)
          : strings.exports.importNotReached,
      );
    } finally {
      setIsBusy(false);
    }
  }

  return (
    <>
      <Tooltip content={strings.exports.importHint} relationship="description">
        <Button
          icon={isBusy ? <Spinner size="extra-tiny" /> : <ArrowImportRegular />}
          disabledFocusable={isBusy}
          onClick={() => input.current?.click()}
        >
          {isBusy ? strings.exports.importing : strings.exports.import}
        </Button>
      </Tooltip>
      <input
        ref={input}
        type="file"
        accept=".json,application/json"
        hidden
        aria-label={strings.exports.import}
        onChange={(event) => {
          const file = event.target.files?.[0];
          // The same file can be chosen again after a problem.
          event.target.value = '';
          if (file) {
            void importFile(file);
          }
        }}
      />
    </>
  );
}
