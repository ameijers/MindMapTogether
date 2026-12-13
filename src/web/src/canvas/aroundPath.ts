import { Position, type EdgeProps } from '@xyflow/react';

type Places = Pick<EdgeProps, 'sourceX' | 'sourceY' | 'sourcePosition' | 'targetX' | 'targetY'>;

/** A curve on the outside of a column, with the middle of it far enough away for a label. */
export function aroundPath({
  sourceX,
  sourceY,
  sourcePosition,
  targetX,
  targetY,
}: Places): [path: string, labelX: number, labelY: number] {
  const direction = sourcePosition === Position.Left ? -1 : 1;
  const outside = direction * Math.max(direction * sourceX, direction * targetX);
  const x = outside + direction * (72 + Math.min(48, Math.abs(targetY - sourceY) / 8));
  const path = `M${String(sourceX)},${String(sourceY)} C${String(x)},${String(sourceY)} ${String(x)},${String(targetY)} ${String(targetX)},${String(targetY)}`;
  // The middle of a cubic curve.
  return [path, (sourceX + targetX + 6 * x) / 8, (sourceY + targetY) / 2];
}
