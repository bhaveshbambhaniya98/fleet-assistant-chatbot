import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { Link } from 'react-router-dom'
import * as api from '../api/client'
import { relativeTime } from '../components/relativeTime'

const MAX_BYTES = 10 * 1024 * 1024

export default function DocumentsPage() {
  const [documents, setDocuments] = useState<api.DocumentInfo[] | null>(null)
  const [uploading, setUploading] = useState(false)
  const [message, setMessage] = useState<{ kind: 'error' | 'ok'; text: string } | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)

  useEffect(() => {
    api.listDocuments()
      .then(setDocuments)
      .catch(e => setMessage({ kind: 'error', text: e instanceof Error ? e.message : 'Could not load documents' }))
  }, [])

  async function reload() {
    setDocuments(await api.listDocuments())
  }

  async function onFile(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    const ext = file.name.toLowerCase().slice(file.name.lastIndexOf('.'))
    if (ext !== '.pdf' && ext !== '.txt') return setMessage({ kind: 'error', text: 'Only .pdf and .txt files can be uploaded.' })
    if (file.size > MAX_BYTES) return setMessage({ kind: 'error', text: 'The file must be 10 MB or smaller.' })

    setUploading(true)
    setMessage(null)
    try {
      const result = await api.uploadDocument(file)
      setMessage({ kind: 'ok', text: `Uploaded ${result.fileName} (${result.chunkCount} chunk${result.chunkCount === 1 ? '' : 's'}).` })
      await reload()
    } catch (err) {
      setMessage({ kind: 'error', text: err instanceof Error ? err.message : 'Upload failed' })
    } finally {
      setUploading(false)
    }
  }

  async function view(doc: api.DocumentInfo) {
    // Open the tab now, while still handling the click, so pop-up blockers allow it; fill it in after the fetch.
    const tab = window.open('', '_blank')
    setMessage(null)
    try {
      const url = URL.createObjectURL(await api.getDocumentFile(doc.id))
      if (tab) tab.location.href = url
      else window.location.assign(url)
      setTimeout(() => URL.revokeObjectURL(url), 60_000)
    } catch (err) {
      tab?.close()
      setMessage({ kind: 'error', text: err instanceof Error ? err.message : 'Could not open the document' })
    }
  }

  async function download(doc: api.DocumentInfo) {
    setMessage(null)
    try {
      const url = URL.createObjectURL(await api.getDocumentFile(doc.id))
      const link = document.createElement('a')
      link.href = url
      link.download = doc.fileName
      link.click()
      setTimeout(() => URL.revokeObjectURL(url), 10_000)
    } catch (err) {
      setMessage({ kind: 'error', text: err instanceof Error ? err.message : 'Could not download the document' })
    }
  }

  async function remove(doc: api.DocumentInfo) {
    if (!window.confirm(`Delete ${doc.fileName}? The assistant will no longer use it.`)) return
    setMessage(null)
    try {
      await api.deleteDocument(doc.id)
      await reload()
    } catch (err) {
      setMessage({ kind: 'error', text: err instanceof Error ? err.message : 'Delete failed' })
    }
  }

  return (
    <div className="mx-auto max-w-3xl p-4 sm:p-6">
      <Link to="/" className="text-sm text-blue-600 hover:underline">← Back to chat</Link>
      <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold text-slate-900">Documents</h1>
          <p className="text-sm text-slate-500">Policies and rules the assistant can answer from. PDF or text, up to 10 MB.</p>
        </div>
        <button
          onClick={() => fileInput.current?.click()}
          disabled={uploading}
          className="rounded-lg bg-blue-600 px-4 py-2 text-sm font-medium text-white hover:bg-blue-700 disabled:opacity-60"
        >
          {uploading ? 'Uploading…' : 'Upload document'}
        </button>
        <input ref={fileInput} type="file" accept=".pdf,.txt" className="hidden" onChange={e => void onFile(e)} />
      </div>

      {message && (
        <p role={message.kind === 'error' ? 'alert' : 'status'}
          className={`mt-4 rounded-md px-3 py-2 text-sm ${message.kind === 'error' ? 'bg-red-50 text-red-700' : 'bg-green-50 text-green-800'}`}>
          {message.text}
        </p>
      )}

      <div className="mt-4 overflow-hidden rounded-lg border border-slate-200 bg-white">
        {documents === null ? (
          <p className="p-4 text-sm text-slate-500">Loading…</p>
        ) : documents.length === 0 ? (
          <p className="p-4 text-sm text-slate-500">No documents yet. Upload a policy to get started.</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-left text-slate-600">
              <tr>
                <th className="px-4 py-2 font-medium">File</th>
                <th className="hidden px-4 py-2 font-medium sm:table-cell">Uploaded</th>
                <th className="px-4 py-2 font-medium">Chunks</th>
                <th className="px-4 py-2"><span className="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {documents.map(d => (
                <tr key={d.id}>
                  <td className="max-w-0 truncate px-4 py-2 sm:max-w-none">{d.fileName}</td>
                  <td className="hidden px-4 py-2 text-slate-500 sm:table-cell">{relativeTime(d.uploadedAt)}</td>
                  <td className="px-4 py-2 text-slate-500">{d.chunkCount}</td>
                  <td className="whitespace-nowrap px-4 py-2 text-right">
                    <button onClick={() => void view(d)} className="text-blue-600 hover:underline"
                      aria-label={`View ${d.fileName}`}>View</button>
                    <button onClick={() => void download(d)} className="ml-3 text-blue-600 hover:underline"
                      aria-label={`Download ${d.fileName}`}>Download</button>
                    <button onClick={() => void remove(d)} className="ml-3 text-red-600 hover:underline"
                      aria-label={`Delete ${d.fileName}`}>Delete</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  )
}
