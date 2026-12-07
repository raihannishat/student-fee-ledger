import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import type { Branch } from '../api/types';

const STORAGE_KEY = 'feeledger.branchId';

interface BranchState {
  branches: Branch[];
  branch: Branch | undefined;
  setBranchId: (id: string) => void;
  isLoading: boolean;
  error: unknown;
}

const BranchContext = createContext<BranchState | null>(null);

function readStored(): string {
  try {
    return localStorage.getItem(STORAGE_KEY) ?? '';
  } catch {
    return '';
  }
}

/** The branch the cashier works at. Chosen in the header and remembered in this browser. */
export function BranchProvider({ children }: { children: ReactNode }) {
  const [branchId, setBranchIdState] = useState(readStored);
  const query = useQuery({ queryKey: ['branches'], queryFn: api.branches });
  const branches = useMemo(() => query.data ?? [], [query.data]);

  // If the stored branch no longer exists, forget it.
  useEffect(() => {
    if (query.isSuccess && branchId && !branches.some((b) => b.id === branchId)) setBranchId('');
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [query.isSuccess, branches]);

  function setBranchId(id: string) {
    setBranchIdState(id);
    try {
      if (id) localStorage.setItem(STORAGE_KEY, id);
      else localStorage.removeItem(STORAGE_KEY);
    } catch {
      // Storage may be unavailable (private mode); the choice then lasts until reload.
    }
  }

  const value: BranchState = {
    branches,
    branch: branches.find((b) => b.id === branchId),
    setBranchId,
    isLoading: query.isLoading,
    error: query.error,
  };
  return <BranchContext.Provider value={value}>{children}</BranchContext.Provider>;
}

export function useBranch(): BranchState {
  const ctx = useContext(BranchContext);
  if (!ctx) throw new Error('useBranch must be used inside BranchProvider');
  return ctx;
}
