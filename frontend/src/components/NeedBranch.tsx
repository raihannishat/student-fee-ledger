import { Link } from 'react-router-dom';
import { useBranch } from '../lib/branch';

export function NeedBranch({ action }: { action: string }) {
  const { branches, isLoading } = useBranch();
  if (isLoading) return null;
  return (
    <div className="banner banner-info">
      {branches.length === 0 ? (
        <span>
          There are no branches yet. <Link to="/setup">Create a branch in Setup</Link> to {action}.
        </span>
      ) : (
        <span>Select your branch at the top of the page to {action}.</span>
      )}
    </div>
  );
}
