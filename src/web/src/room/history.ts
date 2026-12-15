import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useBackend } from '../api/backend';
import { nodeIdsOf } from '../map/rules';
import type { Operation } from '../map/types';
import { useMapStore, useRoom } from './RoomContext';

/** Everything that ever happened to a node, the latest first. Only read when somebody looks. */
export function useHistory(nodeId: string) {
  const { data, isError } = useOperationLog();
  return {
    isError,
    operations: data?.filter((operation) => isAbout(operation, nodeId)).reverse(),
  };
}

/** The whole log of the map, oldest first. Read when somebody looks, and kept up to date. */
export function useOperationLog() {
  const { api } = useBackend();
  const { info } = useRoom();
  const queryClient = useQueryClient();
  const version = useMapStore((state) => state.confirmed?.version ?? 0);
  const queryKey = ['history', info.id];

  const { data, isError, refetch } = useQuery({
    queryKey,
    queryFn: async () => {
      // The log only grows, so there is no need to read the start of it again.
      const operations = [...(queryClient.getQueryData<readonly Operation[]>(queryKey) ?? [])];
      let hasMore = true;
      while (hasMore) {
        const page = await api.getOperations(info.id, operations.at(-1)?.seq ?? 0);
        operations.push(...page.operations);
        hasMore = page.hasMore && page.operations.length > 0;
      }
      return operations;
    },
    staleTime: Infinity,
  });

  useEffect(() => {
    void refetch();
  }, [version, refetch]);

  return { data, isError, refetch };
}

export function isAbout({ payload, changes }: Operation, nodeId: string): boolean {
  switch (payload.kind) {
    case 'AddNodes':
      return payload.nodes.some((node) => node.nodeId === nodeId);
    case 'AddNode':
      // Its neighbours may have got another number in the order, which is not worth mentioning.
      return payload.nodeId === nodeId;
    case 'MoveNode':
      return payload.nodeId === nodeId;
    case 'AddEdge':
      return payload.fromId === nodeId || payload.toId === nodeId;
    case 'DeleteEdge':
      return changes.edges.some((edge) => edge.fromId === nodeId || edge.toId === nodeId);
    case 'UpdateNode':
    case 'SetNodePosition':
    case 'SetPriority':
    case 'SetTask':
    case 'SetStyle':
    case 'SetGroup':
    case 'DeleteGroup':
    case 'AddParent':
    case 'RemoveParent':
      return nodeIdsOf(payload).includes(nodeId);
    default:
      return changes.nodes.some((node) => node.id === nodeId);
  }
}
