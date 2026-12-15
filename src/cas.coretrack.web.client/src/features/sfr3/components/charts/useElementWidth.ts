import { useCallback, useState } from "react";

/**
 * The rendered width of an element, kept current by a ResizeObserver, so an SVG chart draws at real pixels (a scaled
 * viewBox would shrink its labels to unreadable sizes on a phone). 0 until the first measurement.
 */
export function useElementWidth<T extends Element>(): [(node: T | null) => (() => void) | undefined, number] {
  const [width, setWidth] = useState(0);
  const ref = useCallback((node: T | null) => {
    if (!node) return undefined;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width)));
    observer.observe(node);
    return () => observer.disconnect();
  }, []);
  return [ref, width];
}
