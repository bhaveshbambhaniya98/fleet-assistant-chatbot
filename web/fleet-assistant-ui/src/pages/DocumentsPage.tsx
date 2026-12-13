import { Link } from 'react-router-dom'

// Admin-only. Upload, list and delete arrive in phase 3.
export default function DocumentsPage() {
  return (
    <div className="mx-auto max-w-2xl p-6">
      <Link to="/" className="text-sm text-blue-600 hover:underline">← Back to chat</Link>
      <h1 className="mt-4 text-xl font-semibold">Documents</h1>
      <p className="mt-2 text-slate-600">Document upload is coming in the next phase.</p>
    </div>
  )
}
