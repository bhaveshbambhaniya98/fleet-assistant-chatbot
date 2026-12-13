import { useEffect, useRef } from 'react'
import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import { EXAMPLE_QUESTIONS } from './exampleQuestions'

export interface ChatItem {
  key: string
  role: 'user' | 'assistant'
  content: string
  sources?: string[] | null
  error?: boolean
}

interface Props {
  items: ChatItem[]
  waiting: boolean
  onExample: (question: string) => void
}

export default function MessageList({ items, waiting, onExample }: Props) {
  const bottom = useRef<HTMLDivElement>(null)
  const lastContent = items.at(-1)?.content

  // Keep the newest text in view while it streams in.
  useEffect(() => {
    bottom.current?.scrollIntoView({ block: 'end' })
  }, [items.length, lastContent, waiting])

  if (items.length === 0) {
    return (
      <div className="flex flex-1 flex-col items-center justify-center p-6 text-center">
        <h2 className="text-lg font-semibold text-slate-800">Ask about your fleet</h2>
        <p className="mt-1 text-sm text-slate-500">Fuel use, efficiency, trips and vehicles.</p>
        <div className="mt-6 grid w-full max-w-2xl gap-2 sm:grid-cols-2">
          {EXAMPLE_QUESTIONS.map(q => (
            <button key={q} onClick={() => onExample(q)}
              className="rounded-lg border border-slate-200 bg-white px-4 py-3 text-left text-sm text-slate-700 hover:border-blue-400 hover:bg-blue-50">
              {q}
            </button>
          ))}
        </div>
      </div>
    )
  }

  return (
    <div className="flex-1 overflow-y-auto px-3 py-4 sm:px-6">
      <div className="mx-auto max-w-3xl space-y-4">
        {items.map(item => (
          <div key={item.key} className={`flex ${item.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            {item.role === 'user' ? (
              <div className="max-w-[85%] whitespace-pre-wrap rounded-2xl rounded-br-sm bg-blue-600 px-4 py-2 text-white">{item.content}</div>
            ) : (
              <div className={`max-w-[95%] rounded-2xl rounded-bl-sm px-4 py-2 ${item.error ? 'bg-red-50 text-red-700' : 'bg-white text-slate-800 shadow-sm'}`}>
                {item.content
                  ? <div className="prose prose-sm max-w-none prose-table:text-sm"><ReactMarkdown remarkPlugins={[remarkGfm]}>{item.content}</ReactMarkdown></div>
                  : <TypingIndicator />}
                {item.sources && item.sources.length > 0 && (
                  <p className="mt-2 border-t border-slate-100 pt-1 text-xs text-slate-500">Sources: {item.sources.join(', ')}</p>
                )}
              </div>
            )}
          </div>
        ))}
        <div ref={bottom} />
      </div>
    </div>
  )
}

function TypingIndicator() {
  return (
    <span className="flex gap-1 py-2" aria-label="Assistant is typing">
      {[0, 150, 300].map(d => (
        <span key={d} className="h-2 w-2 animate-bounce rounded-full bg-slate-400" style={{ animationDelay: `${d}ms` }} />
      ))}
    </span>
  )
}
