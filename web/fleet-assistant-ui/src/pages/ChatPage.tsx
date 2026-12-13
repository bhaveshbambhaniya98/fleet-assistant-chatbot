import { useCallback, useEffect, useRef, useState } from 'react'
import * as api from '../api/client'
import { useAuth } from '../auth/useAuth'
import Sidebar from '../components/Sidebar'
import MessageList, { type ChatItem } from '../components/MessageList'
import ChatInput from '../components/ChatInput'

const toItem = (m: api.Message): ChatItem => ({ key: `m${m.id}`, role: m.role, content: m.content, sources: m.sources })

export default function ChatPage() {
  const { user, signOut } = useAuth()
  const [conversations, setConversations] = useState<api.Conversation[]>([])
  const [activeId, setActiveId] = useState<number | null>(null)
  const [items, setItems] = useState<ChatItem[]>([])
  const [streaming, setStreaming] = useState(false)
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const abortRef = useRef<AbortController | null>(null)

  const refreshConversations = useCallback(async () => {
    try {
      setConversations(await api.listConversations())
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not load conversations')
    }
  }, [])

  useEffect(() => {
    api.listConversations()
      .then(setConversations)
      .catch(e => setError(e instanceof Error ? e.message : 'Could not load conversations'))
  }, [])

  async function openConversation(id: number) {
    if (streaming) return
    setDrawerOpen(false)
    setActiveId(id)
    setError(null)
    try {
      setItems((await api.getMessages(id)).map(toItem))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not load messages')
    }
  }

  function newChat() {
    if (streaming) return
    setActiveId(null)
    setItems([])
    setError(null)
    setDrawerOpen(false)
  }

  async function removeConversation(id: number) {
    if (!window.confirm('Delete this conversation?')) return
    try {
      await api.deleteConversation(id)
      if (id === activeId) newChat()
      await refreshConversations()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not delete conversation')
    }
  }

  function updateLast(update: (item: ChatItem) => ChatItem) {
    setItems(prev => [...prev.slice(0, -1), update(prev[prev.length - 1])])
  }

  async function send(text: string) {
    if (streaming) return
    setError(null)
    const stamp = Date.now()
    setItems(prev => [
      ...prev,
      { key: `u${stamp}`, role: 'user', content: text },
      { key: `a${stamp}`, role: 'assistant', content: '' },
    ])
    setStreaming(true)
    const controller = new AbortController()
    abortRef.current = controller
    let conversationId = activeId

    try {
      const stream = await api.streamChat(activeId, text, controller.signal)
      conversationId = stream.conversationId
      if (activeId === null) {
        setActiveId(conversationId)
        void refreshConversations()
      }
      for await (const chunk of stream.chunks) {
        updateLast(item => ({ ...item, content: item.content + chunk }))
      }
      // Reload from the server to get saved ids and document sources.
      setItems((await api.getMessages(conversationId)).map(toItem))
    } catch (e) {
      if (controller.signal.aborted) {
        updateLast(item => ({ ...item, content: (item.content || '') + ' [interrupted]' }))
      } else {
        const message = e instanceof Error ? e.message : 'Something went wrong'
        updateLast(item => ({ ...item, content: message, error: true }))
      }
    } finally {
      setStreaming(false)
      abortRef.current = null
      void refreshConversations()
    }
  }

  function stop() {
    abortRef.current?.abort()
  }

  if (!user) return null

  return (
    <div className="flex h-full bg-slate-50">
      <Sidebar
        user={user}
        conversations={conversations}
        activeId={activeId}
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        onSelect={id => void openConversation(id)}
        onNew={newChat}
        onDelete={id => void removeConversation(id)}
        onSignOut={signOut}
      />
      <main className="flex min-w-0 flex-1 flex-col">
        <header className="flex items-center gap-3 border-b border-slate-200 bg-white px-3 py-2">
          <button onClick={() => setDrawerOpen(true)} className="rounded p-1.5 hover:bg-slate-100 md:hidden" aria-label="Open conversations">
            <svg viewBox="0 0 20 20" fill="currentColor" className="h-5 w-5" aria-hidden>
              <path fillRule="evenodd" d="M2 4.75A.75.75 0 0 1 2.75 4h14.5a.75.75 0 0 1 0 1.5H2.75A.75.75 0 0 1 2 4.75Zm0 5A.75.75 0 0 1 2.75 9h14.5a.75.75 0 0 1 0 1.5H2.75A.75.75 0 0 1 2 9.75Zm0 5a.75.75 0 0 1 .75-.75h14.5a.75.75 0 0 1 0 1.5H2.75a.75.75 0 0 1-.75-.75Z" clipRule="evenodd" />
            </svg>
          </button>
          <h1 className="truncate font-semibold text-slate-800">
            {conversations.find(c => c.id === activeId)?.title ?? 'Fleet Assistant'}
          </h1>
        </header>
        {error && <div role="alert" className="bg-red-50 px-4 py-2 text-sm text-red-700">{error}</div>}
        <MessageList items={items} waiting={streaming} onExample={q => void send(q)} />
        <ChatInput streaming={streaming} onSend={q => void send(q)} onStop={stop} />
      </main>
    </div>
  )
}
