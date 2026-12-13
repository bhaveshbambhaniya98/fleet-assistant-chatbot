import { Link } from 'react-router-dom'
import type { Conversation, User } from '../api/client'
import { relativeTime } from './relativeTime'

interface Props {
  user: User
  conversations: Conversation[]
  activeId: number | null
  open: boolean
  onClose: () => void
  onSelect: (id: number) => void
  onNew: () => void
  onDelete: (id: number) => void
  onSignOut: () => void
}

/** Conversation list. A fixed column on desktop, a slide-in drawer below the md breakpoint. */
export default function Sidebar({ user, conversations, activeId, open, onClose, onSelect, onNew, onDelete, onSignOut }: Props) {
  return (
    <>
      {open && <div className="fixed inset-0 z-20 bg-black/40 md:hidden" onClick={onClose} aria-hidden />}
      <aside
        className={`fixed inset-y-0 left-0 z-30 flex w-72 flex-col bg-slate-900 text-slate-100 transition-transform md:static md:translate-x-0 ${open ? 'translate-x-0' : '-translate-x-full'}`}
      >
        <div className="p-3">
          <button onClick={onNew} className="w-full rounded-md border border-slate-600 px-3 py-2 text-left text-sm hover:bg-slate-800">
            + New chat
          </button>
        </div>
        <nav className="flex-1 overflow-y-auto px-2" aria-label="Conversations">
          {conversations.length === 0 && <p className="px-2 py-4 text-sm text-slate-400">No conversations yet.</p>}
          <ul className="space-y-1">
            {conversations.map(c => (
              <li key={c.id} className={`group flex items-center rounded-md ${c.id === activeId ? 'bg-slate-700' : 'hover:bg-slate-800'}`}>
                <button onClick={() => onSelect(c.id)} className="min-w-0 flex-1 px-3 py-2 text-left">
                  <span className="block truncate text-sm">{c.title}</span>
                  <span className="block text-xs text-slate-400">{relativeTime(c.updatedAt)}</span>
                </button>
                <button
                  onClick={() => onDelete(c.id)}
                  aria-label={`Delete conversation ${c.title}`}
                  className="mr-1 rounded p-1.5 text-slate-400 hover:bg-slate-600 hover:text-white md:opacity-0 md:group-hover:opacity-100 md:focus:opacity-100"
                >
                  <svg viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4" aria-hidden>
                    <path fillRule="evenodd" d="M8.75 1A2.75 2.75 0 0 0 6 3.75v.44c-.8.08-1.57.18-2.35.3a.75.75 0 1 0 .23 1.49l.15-.03.84 10.52A2.75 2.75 0 0 0 7.6 19h4.8a2.75 2.75 0 0 0 2.74-2.53l.84-10.52.15.03a.75.75 0 0 0 .23-1.49A41 41 0 0 0 14 4.19v-.44A2.75 2.75 0 0 0 11.25 1h-2.5ZM10 4c.84 0 1.67.03 2.5.08v-.33c0-.69-.56-1.25-1.25-1.25h-2.5c-.69 0-1.25.56-1.25 1.25v.33C8.33 4.03 9.16 4 10 4Z" clipRule="evenodd" />
                  </svg>
                </button>
              </li>
            ))}
          </ul>
        </nav>
        <div className="border-t border-slate-700 p-3 text-sm">
          <div className="truncate">{user.name}</div>
          <div className="text-xs text-slate-400">{user.role}</div>
          <div className="mt-2 flex gap-3">
            {user.role === 'Admin' && <Link to="/documents" className="text-blue-300 hover:underline">Documents</Link>}
            {user.role === 'Admin' && <Link to="/reports" className="text-blue-300 hover:underline">Reports</Link>}
            <button onClick={onSignOut} className="text-slate-300 hover:underline">Sign out</button>
          </div>
        </div>
      </aside>
    </>
  )
}
