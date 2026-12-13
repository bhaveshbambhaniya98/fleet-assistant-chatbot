import { useState, type KeyboardEvent } from 'react'

interface Props {
  streaming: boolean
  onSend: (text: string) => void
  onStop: () => void
}

const MAX_LENGTH = 2000

export default function ChatInput({ streaming, onSend, onStop }: Props) {
  const [text, setText] = useState('')
  const trimmed = text.trim()

  function send() {
    if (!trimmed || streaming) return
    onSend(trimmed)
    setText('')
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    // Enter sends, Shift+Enter adds a new line.
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault()
      send()
    }
  }

  return (
    <div className="border-t border-slate-200 bg-white p-3">
      <div className="mx-auto flex max-w-3xl items-end gap-2">
        <textarea
          value={text}
          onChange={e => setText(e.target.value)}
          onKeyDown={onKeyDown}
          rows={2}
          maxLength={MAX_LENGTH}
          placeholder="Ask a question… (Enter to send, Shift+Enter for a new line)"
          aria-label="Message"
          className="max-h-48 min-h-[2.75rem] flex-1 resize-y rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-blue-500 focus:outline-none"
        />
        {streaming ? (
          <button onClick={onStop} className="rounded-lg bg-slate-700 px-4 py-2 text-sm font-medium text-white hover:bg-slate-800">
            Stop
          </button>
        ) : (
          <button onClick={send} disabled={!trimmed}
            className="rounded-lg bg-blue-600 px-4 py-2 text-sm font-medium text-white hover:bg-blue-700 disabled:opacity-50">
            Send
          </button>
        )}
      </div>
    </div>
  )
}
