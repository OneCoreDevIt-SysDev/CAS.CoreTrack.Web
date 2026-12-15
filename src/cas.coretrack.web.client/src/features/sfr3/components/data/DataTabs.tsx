import { AGGREGATE_COLUMNS, METRIC_COLUMNS, aggregateRowClass } from "@features/sfr3/components/data/columns";
import { AggregateFilters, MetricFilters } from "@features/sfr3/components/data/RowFilters";
import { Sfr3DataTab } from "@features/sfr3/components/data/Sfr3DataTab";
import { useSfr3RowTable } from "@features/sfr3/hooks/useSfr3RowTable";
import { AGGREGATE_SORT_KEYS, METRIC_SORT_KEYS } from "@features/sfr3/lib/dataTabs";
import { useSfr3Aggregates, useSfr3Metrics } from "@features/sfr3/queries";

/** Performance Metrics: GET api/sfr3/metrics (current rows only, BR-SFR3-005). */
export function PerformanceMetricsTab() {
  const rows = useSfr3RowTable("metrics");
  const query = useSfr3Metrics(rows.request);
  return (
    <Sfr3DataTab rows={rows} query={query} columns={METRIC_COLUMNS} sortKeys={METRIC_SORT_KEYS} filters={<MetricFilters rows={rows} />} />
  );
}

/** Scorecard Aggregate: GET api/sfr3/aggregates; the imported Color is shown here only (ruling R9). */
export function ScorecardAggregateTab() {
  const rows = useSfr3RowTable("aggregates");
  const query = useSfr3Aggregates(rows.request);
  return (
    <Sfr3DataTab
      rows={rows} query={query} columns={AGGREGATE_COLUMNS} sortKeys={AGGREGATE_SORT_KEYS}
      filters={<AggregateFilters rows={rows} />} rowClassName={aggregateRowClass}
    />
  );
}
