import { useCallback, useEffect, useState } from 'react';

export interface LoadState<T> {
  data: T | null;
  error: string | null;
  loading: boolean;
  reload: () => void;
}

/** Loads data when the page opens and whenever its inputs change; `reload` fetches it again. */
export function useLoad<T>(load: (signal: AbortSignal) => Promise<T>, inputs: unknown[] = []): LoadState<T> {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [tick, setTick] = useState(0);

  // eslint-disable-next-line react-hooks/exhaustive-deps
  const stableLoad = useCallback(load, inputs);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    stableLoad(controller.signal)
      .then((value) => { setData(value); setError(null); })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : 'Erreur inconnue');
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [stableLoad, tick]);

  return { data, error, loading, reload: () => setTick((value) => value + 1) };
}
