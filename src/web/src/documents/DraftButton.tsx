import { Button } from '@fluentui/react-components';
import { BranchForkRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { strings } from '../strings';
import { useCanDraft, useDocument, useDocumentActions } from './documents';

/** In the chat, below the message that a document is ready. */
export function DraftButton({ documentId }: { readonly documentId: string }) {
  const document = useDocument(documentId);
  const canDraft = useCanDraft(document);
  const { draft } = useDocumentActions();
  const { mutate, isPending } = useMutation({ mutationFn: () => draft(documentId) });
  return canDraft ? (
    <div>
      <Button
        size="small"
        icon={<BranchForkRegular />}
        disabled={isPending}
        onClick={() => {
          mutate();
        }}
      >
        {strings.documents.draftFromThis}
      </Button>
    </div>
  ) : null;
}
