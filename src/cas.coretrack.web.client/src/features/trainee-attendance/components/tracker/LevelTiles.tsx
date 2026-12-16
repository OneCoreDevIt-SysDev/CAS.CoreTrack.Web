import { SummaryTiles, type SummaryTile } from "@shared/coretrack/components/SummaryTiles";
import { levelLabel, levelTileTone } from "@features/trainee-attendance/lib/levels";

interface LevelTilesProps {
  tiles: readonly { level: number; count: number }[];
  /** The tile filtering the table, or null. */
  active: number | null;
  onSelect: (level: number) => void;
  isLoading: boolean;
}

/**
 * One tile per level with its trainee count (old LevelTiles). A tile is a pill-style toggle: clicking it filters the
 * table to that level, clicking it again clears the filter. Figures are amber from Level 2 and red only at Level 4.
 */
export function LevelTiles({ tiles, active, onSelect, isLoading }: LevelTilesProps) {
  const summary: SummaryTile[] = tiles.map(({ level, count }) => ({
    key: String(level),
    label: levelLabel(level),
    value: count,
    tone: levelTileTone(level),
    onSelect: () => onSelect(level),
    selected: active === level,
  }));

  return (
    <SummaryTiles
      label="Trainees per level" tiles={summary} isLoading={isLoading} placeholderCount={5}
      className="grid-cols-3 md:grid-cols-5 lg:grid-cols-5"
    />
  );
}
