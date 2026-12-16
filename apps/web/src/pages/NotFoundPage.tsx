import { Link } from 'react-router';
import { LinkButton } from '../components/ui';

export default function NotFoundPage() {
  return (
    <div className="page-narrow stack">
      <p className="eyebrow">404</p>
      <h1>Page not found</h1>
      <p className="lede">
        The address may be mistyped, or it may point to a project or share link that no longer
        exists.
      </p>
      <div className="row">
        <LinkButton to="/projects">Go to my projects</LinkButton>
        <Link to="/">Back to the start</Link>
      </div>
    </div>
  );
}
