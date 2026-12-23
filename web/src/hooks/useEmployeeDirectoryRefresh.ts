import { useEffect } from 'react';

const directory = new EventTarget();

export function refreshEmployeeDirectory() {
  directory.dispatchEvent(new Event('change'));
}

export function useEmployeeDirectoryRefresh(refresh?: () => void) {
  useEffect(() => {
    if (!refresh) return;
    directory.addEventListener('change', refresh);
    return () => directory.removeEventListener('change', refresh);
  }, [refresh]);
}
