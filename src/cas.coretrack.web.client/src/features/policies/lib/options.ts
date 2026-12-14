/** Picker-list helpers for the upload and Add Employee dialogs. Pure. */
import type { DropDownDto } from "@shared/types/api.types";

/**
 * Options whose name contains every word of `query` (case-insensitive), in their order.
 *
 * @example
 * filterOptions([{ id: 1, name: "Juan Dela Cruz" }, { id: 2, name: "Ana Reyes" }], "cruz j") // → [{ id: 1, … }]
 * filterOptions(options, "  ") // → options
 */
export function filterOptions(options: readonly DropDownDto[], query: string): DropDownDto[] {
  const words = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (words.length === 0) return [...options];
  return options.filter((option) => {
    const name = option.name.toLowerCase();
    return words.every((word) => name.includes(word));
  });
}

/**
 * Turns `id` on or off, keeping the selection in the options' order. Ids no longer offered are kept (the caller
 * prunes them with `keepOffered` once the lists have loaded).
 *
 * @example
 * toggleId([3, 1, 2], [2], 1, true)  // → [1, 2]
 * toggleId([3, 1, 2], [1, 2], 1, false) // → [2]
 */
export function toggleId(order: readonly number[], selected: readonly number[], id: number, on: boolean): number[] {
  const next = new Set(selected);
  if (on) next.add(id);
  else next.delete(id);
  const ordered = order.filter((value) => next.has(value));
  return [...ordered, ...[...next].filter((value) => !order.includes(value))];
}

/**
 * The chosen ids still offered (a narrower department choice drops its business units and employees). Returns the
 * same array when nothing changes, so a form value is not rewritten needlessly.
 *
 * @example
 * keepOffered([1, 2, 3], [{ id: 1, name: "a" }, { id: 3, name: "c" }]) // → [1, 3]
 * const same = [1]; keepOffered(same, [{ id: 1, name: "a" }]) === same  // → true
 */
export function keepOffered(selected: readonly number[], options: readonly DropDownDto[]): readonly number[] {
  const offered = new Set(options.map((option) => option.id));
  const kept = selected.filter((id) => offered.has(id));
  return kept.length === selected.length ? selected : kept;
}

/**
 * A picker's label as the object of "Could not load …".
 *
 * @example
 * pickerSubject("Select Departments")                  // → "the departments"
 * pickerSubject("Select Business Units (optional)")    // → "the business units"
 */
export function pickerSubject(label: string): string {
  return label.replace(/\s*\(optional\)$/i, "").replace(/^Select\s+/i, "the ").toLowerCase();
}

/**
 * The names of the chosen employees, learned from the list on screen when they were picked (ISS-010: the
 * selection spans roster teams, so a chip or a skipped line can name someone whose team's list is no longer shown).
 * Returns the same map when nothing new is learned.
 *
 * @example
 * rememberNames(new Map(), [2001], [{ id: 2001, name: "Juan Dela Cruz" }]) // → Map { 2001 → "Juan Dela Cruz" }
 * const known = new Map([[2001, "Juan"]]); rememberNames(known, [2001], []) === known // → true
 */
export function rememberNames(
  known: ReadonlyMap<number, string>,
  chosen: readonly number[],
  options: readonly DropDownDto[],
): ReadonlyMap<number, string> {
  const learned = options.filter((option) => chosen.includes(option.id) && known.get(option.id) !== option.name);
  if (learned.length === 0) return known;
  const next = new Map(known);
  for (const option of learned) next.set(option.id, option.name);
  return next;
}

/**
 * The selection as removable chips, once per id, in the selection's order; an unknown name reads "Employee #id" (as
 * the Add Employee skipped list does).
 *
 * @example
 * selectedChips([2002, 2001, 2002], new Map([[2001, "Juan Dela Cruz"]]))
 * // → [{ id: 2002, name: "Employee #2002" }, { id: 2001, name: "Juan Dela Cruz" }]
 */
export function selectedChips(chosen: readonly number[], names: ReadonlyMap<number, string>): DropDownDto[] {
  return [...new Set(chosen)].map((id) => ({ id, name: names.get(id) ?? `Employee #${id}` }));
}
