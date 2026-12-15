import { useEffect, useState, type UIEvent } from "react";

interface Edges {
  /** Content is hidden to the left (the bar has been scrolled). */
  left: boolean;
  /** Content is hidden to the right. */
  right: boolean;
}

const NONE: Edges = { left: false, right: false };

/** 1 px of slack: zoomed and high-DPI screens report fractional scroll positions. */
function edgesOf(node: HTMLElement): Edges {
  const max = node.scrollWidth - node.clientWidth;
  return { left: node.scrollLeft > 1, right: node.scrollLeft < max - 1 };
}

const same = (a: Edges, b: Edges) => a.left === b.left && a.right === b.right;

/** Scrolls the bar only (never the page) so the `data-tab={active}` element shows, clear of the edge fades. */
function keepInView(node: HTMLElement, active: string) {
  const tab = node.querySelector<HTMLElement>(`[data-tab="${active}"]`);
  if (!tab) return;
  const box = node.getBoundingClientRect();
  const target = tab.getBoundingClientRect();
  if (target.left < box.left) node.scrollBy({ left: target.left - box.left - 48 });
  else if (target.right > box.right) node.scrollBy({ left: target.right - box.right + 48 });
}

/**
 * Which edges of a horizontal scroller clip its content, kept current on scroll and resize, plus a `scroll(±1)` that
 * moves it most of a width. The element carrying `data-tab={active}` is kept in view when `active` changes and when the
 * bar resizes (the web font loading late widens the tabs after the first layout).
 */
export function useScrollEdges<T extends HTMLElement>(active: string) {
  const [node, setNode] = useState<T | null>(null);
  const [edges, setEdges] = useState<Edges>(NONE);

  useEffect(() => {
    if (!node) return undefined;
    // The first observation fires straight away, so the edges are right before anything scrolls.
    const observer = new ResizeObserver(() => {
      keepInView(node, active);
      setEdges((previous) => {
        const next = edgesOf(node);
        return same(previous, next) ? previous : next;
      });
    });
    observer.observe(node);
    if (node.firstElementChild) observer.observe(node.firstElementChild);
    return () => observer.disconnect();
  }, [node, active]);

  return {
    /** The callback ref for the scroller. */
    attach: setNode,
    left: edges.left,
    right: edges.right,
    update: (event: UIEvent<T>) => {
      const next = edgesOf(event.currentTarget);
      setEdges((previous) => (same(previous, next) ? previous : next));
    },
    scroll: (direction: 1 | -1) => node?.scrollBy({ left: direction * node.clientWidth * 0.7, behavior: "smooth" }),
  };
}
