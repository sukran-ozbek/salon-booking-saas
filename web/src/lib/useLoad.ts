"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { ApiError } from "./api";

type State<T> = { key: string | null; data: T | null; error: ApiError | null };

/**
 * Loads data when `key` changes (pass null to wait). Answers for an older key are dropped,
 * so a slow response can't overwrite a newer one.
 */
export function useLoad<T>(load: () => Promise<T>, key: string | null) {
  const [state, setState] = useState<State<T>>({ key: null, data: null, error: null });
  const [attempt, setAttempt] = useState(0);
  const loadRef = useRef(load);

  useEffect(() => {
    loadRef.current = load;
  });

  const requestKey = key === null ? null : `${key}#${attempt}`;

  useEffect(() => {
    if (requestKey === null) return;
    let stale = false;
    loadRef.current().then(
      (data) => {
        if (!stale) setState({ key: requestKey, data, error: null });
      },
      (e: unknown) => {
        if (!stale) {
          const error = e instanceof ApiError ? e : new ApiError(0, "unknown", "Something went wrong.");
          setState((s) => ({ key: requestKey, data: s.data, error }));
        }
      },
    );
    return () => {
      stale = true;
    };
  }, [requestKey]);

  const loading = requestKey !== null && state.key !== requestKey;
  const reload = useCallback(() => setAttempt((n) => n + 1), []);
  const setData = useCallback((data: T) => setState((s) => ({ ...s, data })), []);

  return { data: state.data, error: loading ? null : state.error, loading, reload, setData };
}
