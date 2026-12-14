import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import * as api from '../api/client'
import { relativeTime } from '../components/relativeTime'
import { useAuth } from '../auth/useAuth'

const STATUS_STYLE: Record<api.ReportStatus, string> = {
  PendingApproval: 'bg-amber-100 text-amber-800',
  Approved: 'bg-green-100 text-green-800',
  Rejected: 'bg-red-100 text-red-700',
}
const STATUS_LABEL: Record<api.ReportStatus, string> = {
  PendingApproval: 'Pending approval',
  Approved: 'Approved',
  Rejected: 'Rejected',
}

function currentMonth() {
  const now = new Date()
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`
}

function previousMonth() {
  const d = new Date()
  d.setDate(1)
  d.setMonth(d.getMonth() - 1)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`
}

export default function ReportsPage() {
  const isAdmin = useAuth().user?.role === 'Admin'
  const [reports, setReports] = useState<api.Report[] | null>(null)
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [month, setMonth] = useState(previousMonth)
  const [generating, setGenerating] = useState(false)
  const [reviewing, setReviewing] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.listReports()
      .then(list => {
        setReports(list)
        setSelectedId(list[0]?.id ?? null)
      })
      .catch(e => setError(e instanceof Error ? e.message : 'Could not load reports'))
  }, [])

  const selected = reports?.find(r => r.id === selectedId) ?? null

  async function generate() {
    setGenerating(true)
    setError(null)
    try {
      const report = await api.generateReport(month)
      setReports(prev => [report, ...(prev ?? [])])
      setSelectedId(report.id)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not generate the report')
    } finally {
      setGenerating(false)
    }
  }

  async function review(action: 'approve' | 'reject') {
    if (!selected) return
    setReviewing(true)
    setError(null)
    try {
      const result = action === 'approve' ? await api.approveReport(selected.id) : await api.rejectReport(selected.id)
      setReports(prev => prev?.map(r => r.id === result.id ? { ...r, status: result.status, reviewedAt: new Date().toISOString() } : r) ?? null)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not update the report')
    } finally {
      setReviewing(false)
    }
  }

  return (
    <div className="mx-auto max-w-6xl p-4 sm:p-6">
      <Link to="/" className="text-sm text-blue-600 hover:underline">← Back to chat</Link>
      <div className="mt-4 flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold text-slate-900">Monthly fuel reports</h1>
          <p className="text-sm text-slate-500">
            {isAdmin
              ? 'Written by the report agent from fleet data. A report is final only after an Admin approves it.'
              : 'Approved monthly reports, written by the report agent from fleet data and checked by an Admin.'}
          </p>
        </div>
        {isAdmin && <div className="flex items-end gap-2">
          <label className="text-sm">
            <span className="block text-slate-700">Month</span>
            <input type="month" value={month} max={currentMonth()} onChange={e => setMonth(e.target.value)} disabled={generating}
              className="mt-1 rounded-md border border-slate-300 px-3 py-2 focus:border-blue-500 focus:outline-none" />
          </label>
          <button onClick={() => void generate()} disabled={generating || !month}
            className="rounded-lg bg-blue-600 px-4 py-2 text-sm font-medium text-white hover:bg-blue-700 disabled:opacity-60">
            {generating ? 'Generating…' : 'Generate'}
          </button>
        </div>}
      </div>

      {generating && (
        <p role="status" className="mt-4 rounded-md bg-blue-50 px-3 py-2 text-sm text-blue-800">
          The agent is gathering data and writing the report. With a local model this can take several minutes.
        </p>
      )}
      {error && <p role="alert" className="mt-4 rounded-md bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <div className="mt-4 grid gap-4 md:grid-cols-[16rem_1fr]">
        <ul className="space-y-1" aria-label="Reports">
          {reports === null && <li className="text-sm text-slate-500">Loading…</li>}
          {reports?.length === 0 && <li className="text-sm text-slate-500">{isAdmin ? 'No reports yet.' : 'No approved reports yet.'}</li>}
          {reports?.map(r => (
            <li key={r.id}>
              <button onClick={() => setSelectedId(r.id)}
                className={`w-full rounded-md border px-3 py-2 text-left ${r.id === selectedId ? 'border-blue-400 bg-blue-50' : 'border-slate-200 bg-white hover:bg-slate-50'}`}>
                <span className="block font-medium text-slate-800">{r.month}</span>
                <span className="mt-1 flex items-center gap-2 text-xs">
                  <span className={`rounded px-1.5 py-0.5 ${STATUS_STYLE[r.status]}`}>{STATUS_LABEL[r.status]}</span>
                  <span className="text-slate-500">{relativeTime(r.createdAt)}</span>
                </span>
              </button>
            </li>
          ))}
        </ul>

        <section className="min-w-0 rounded-lg border border-slate-200 bg-white">
          {selected ? (
            <>
              <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 px-4 py-3">
                <span className={`rounded px-2 py-0.5 text-sm ${STATUS_STYLE[selected.status]}`}>{STATUS_LABEL[selected.status]}</span>
                {isAdmin && selected.status === 'PendingApproval' && (
                  <div className="flex gap-2">
                    <button onClick={() => void review('reject')} disabled={reviewing}
                      className="rounded-lg border border-red-300 px-4 py-1.5 text-sm font-medium text-red-700 hover:bg-red-50 disabled:opacity-60">
                      Reject
                    </button>
                    <button onClick={() => void review('approve')} disabled={reviewing}
                      className="rounded-lg bg-green-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-green-700 disabled:opacity-60">
                      Approve
                    </button>
                  </div>
                )}
              </div>
              <div className="prose prose-sm max-w-none overflow-x-auto p-4 prose-table:text-sm">
                <ReactMarkdown remarkPlugins={[remarkGfm]}>{selected.content}</ReactMarkdown>
              </div>
            </>
          ) : (
            <p className="p-4 text-sm text-slate-500">{isAdmin ? 'Choose a month and click Generate, or pick a report from the list.' : 'Pick a report from the list.'}</p>
          )}
        </section>
      </div>
    </div>
  )
}
