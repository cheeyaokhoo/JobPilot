import { useCallback, useMemo, useState, type ReactNode } from 'react'
import type { CompanyView, Evidence, ReportClaim } from '../../types/companies'
import {
  claimKindDescription,
  formatSourceDate,
  formatWhen,
  groupClaims,
  hostOf,
  isOpinion,
  kindLabel,
  safeExternalUrl,
  sourceCategoryLabel,
  sourceMethodLabel,
  sourceNumbers,
  subTopicLabel,
} from '../format'

// Every report string is untrusted data from the research pipeline: it is rendered
// as React text only (no markup, no dangerouslySetInnerHTML), and links come only
// from sources[].url after an https check.

const kindClasses: Record<string, string> = {
  VerifiedFact: 'border-slate-300 bg-white text-slate-800',
  ReportedClaim: 'border-slate-200 bg-slate-50 text-slate-700',
  EmployeeOpinion: 'border-violet-200 bg-violet-50 text-violet-900',
  CandidateOpinion: 'border-sky-200 bg-sky-50 text-sky-900',
  AIInterpretation: 'border-slate-200 bg-slate-100 text-slate-700',
}

const sectionAccent: Record<string, string> = {
  'positive-feedback': 'border-l-emerald-300',
  concerns: 'border-l-amber-300',
}

export default function ResearchReport({ view }: { view: CompanyView }) {
  const sources = useMemo(() => (Array.isArray(view.sources) ? view.sources : []), [view.sources])
  const numbers = useMemo(() => sourceNumbers(sources), [sources])
  const sections = useMemo(() => groupClaims(view.report), [view.report])
  const [highlighted, setHighlighted] = useState<string | null>(null)
  const report = view.report
  if (!report) return null

  const hasEmployee = sections.some((section) => section.claims.some((claim) => claim.kind === 'EmployeeOpinion'))
  const hasCandidate = sections.some((section) => section.claims.some((claim) => claim.kind === 'CandidateOpinion'))
  const anyClaims = sections.some((section) => section.claims.length > 0)
  const limitations = Array.isArray(report.limitations) ? report.limitations.filter((text) => typeof text === 'string' && text.trim()) : []

  return (
    <div className="space-y-5">
      {!anyClaims && (
        <p className="rounded-xl border border-slate-200 bg-slate-50 p-4 text-sm leading-6 text-slate-700">
          The research found no information from permitted public sources that could be included. This is common for smaller or
          newer employers and says nothing about the company.
        </p>
      )}

      {sections.map((section) => {
        if (section.claims.length === 0) {
          // One neutral line for missing opinions; other empty sections are omitted.
          if (section.id === 'employee-experience' && anyClaims && !hasEmployee) {
            return (
              <ReportSection key={section.id} id={section.id} title={section.title}>
                <p className="text-sm text-slate-600">No employee feedback is available from permitted research sources.</p>
              </ReportSection>
            )
          }
          if (section.id === 'interview' && anyClaims && !hasCandidate) {
            return (
              <ReportSection key={section.id} id={section.id} title={section.title}>
                <p className="text-sm text-slate-600">No interview experiences are available from permitted research sources.</p>
              </ReportSection>
            )
          }
          return null
        }
        return (
          <ReportSection key={section.id} id={section.id} title={section.title} accent={sectionAccent[section.id]}>
            {section.claims.some(isOpinion) && (
              <p className="mb-3 text-xs text-slate-500">Individual opinions from the cited sources. They are not established facts about the whole company.</p>
            )}
            {section.id === 'employee-experience' ? (
              <EmployeeThemes claims={section.claims} numbers={numbers} onReference={setHighlighted} />
            ) : (
              <ClaimList claims={section.claims} numbers={numbers} onReference={setHighlighted} />
            )}
          </ReportSection>
        )
      })}

      <section aria-labelledby="sources-heading" className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-6">
        <h2 id="sources-heading" className="text-base font-semibold text-slate-900">
          Sources and research limitations
        </h2>
        <p className="mt-1 text-xs text-slate-500">
          Listing a source does not mean JobPilot verified it. Search result summaries are short excerpts shown by a search
          service; retrieved pages were read directly.
        </p>
        {sources.length > 0 ? (
          <ol className="mt-4 space-y-3">
            {sources.map((source, index) => (
              <SourceEntry key={`${source.id}-${index}`} source={source} number={index + 1} highlighted={highlighted === source.id} />
            ))}
          </ol>
        ) : (
          <p className="mt-3 text-sm text-slate-600">No sources were kept for this report.</p>
        )}
        {limitations.length > 0 && (
          <div className="mt-5">
            <h3 className="text-sm font-semibold text-slate-900">Limitations</h3>
            <ul className="mt-2 list-disc space-y-1 pl-5 text-sm leading-6 text-slate-700">
              {limitations.map((text, index) => (
                <li key={index} className="break-words">
                  {text}
                </li>
              ))}
            </ul>
          </div>
        )}
      </section>
    </div>
  )
}

function ReportSection({ id, title, accent, children }: { id: string; title: string; accent?: string; children: ReactNode }) {
  return (
    <section
      aria-labelledby={`${id}-heading`}
      className={`rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-6 ${accent ? `border-l-4 ${accent}` : ''}`}
    >
      <h2 id={`${id}-heading`} className="mb-3 text-base font-semibold text-slate-900">
        {title}
      </h2>
      {children}
    </section>
  )
}

function EmployeeThemes({ claims, numbers, onReference }: ClaimListProps) {
  const themes = Object.keys(subTopicLabel).map((topic) => ({ topic, claims: claims.filter((claim) => claim.topic === topic) }))
  return (
    <div className="space-y-4">
      {themes
        .filter((theme) => theme.claims.length > 0)
        .map((theme) => (
          <div key={theme.topic}>
            <h3 className="mb-2 text-sm font-medium text-slate-800">{subTopicLabel[theme.topic]}</h3>
            <ClaimList claims={theme.claims} numbers={numbers} onReference={onReference} />
          </div>
        ))}
    </div>
  )
}

interface ClaimListProps {
  claims: ReportClaim[]
  numbers: Map<string, number>
  onReference: (sourceId: string) => void
}

function ClaimList({ claims, numbers, onReference }: ClaimListProps) {
  return (
    <ul className="space-y-3">
      {claims.map((claim, index) => (
        <ClaimItem key={index} claim={claim} number={numbers.get(claim.evidenceId) ?? null} onReference={onReference} />
      ))}
    </ul>
  )
}

function ClaimItem({ claim, number, onReference }: { claim: ReportClaim; number: number | null; onReference: (id: string) => void }) {
  const label = kindLabel(claim.kind)
  const focusSource = useCallback(() => {
    onReference(claim.evidenceId)
    const target = document.getElementById(`source-${number}`)
    target?.focus()
    target?.scrollIntoView?.({ block: 'nearest' })
  }, [claim.evidenceId, number, onReference])

  return (
    <li className="text-sm leading-6 text-slate-800">
      <span
        className={`mr-2 inline-flex rounded-md border px-1.5 py-0 align-[1px] text-[11px] font-medium leading-5 ${kindClasses[claim.kind] ?? 'border-slate-200 bg-white text-slate-600'}`}
        title={claimKindDescription[claim.kind]}
      >
        {label}
      </span>
      <span className="break-words">{claim.text}</span>
      {number !== null ? (
        <a
          href={`#source-${number}`}
          onClick={(event) => {
            event.preventDefault()
            focusSource()
          }}
          className="ml-1 rounded px-0.5 align-super text-[11px] font-semibold text-indigo-700 hover:underline focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-indigo-600"
          aria-label={`Source ${number}`}
        >
          [{number}]
        </a>
      ) : (
        <span className="ml-1 text-xs text-slate-500">(source not available)</span>
      )}
      {typeof claim.quote === 'string' && claim.quote.trim() && claim.quote.trim() !== claim.text.trim() && (
        <span className="mt-1 block border-l-2 border-slate-200 pl-3 text-xs leading-5 text-slate-600 break-words">
          <span className="sr-only">Supporting excerpt: </span>“{claim.quote}”
        </span>
      )}
    </li>
  )
}

function SourceEntry({ source, number, highlighted }: { source: Evidence; number: number; highlighted: boolean }) {
  const url = safeExternalUrl(source.url)
  const host = hostOf(source.url)
  const published = formatSourceDate(source.date)
  const observed = formatWhen(source.observedAt)
  const title = typeof source.title === 'string' && source.title.trim() ? source.title : host ?? 'Untitled source'
  return (
    <li
      id={`source-${number}`}
      tabIndex={-1}
      className={`rounded-xl border p-3 text-sm outline-none transition-colors focus-visible:ring-2 focus-visible:ring-indigo-500 ${
        highlighted ? 'border-indigo-300 bg-indigo-50/50' : 'border-slate-200'
      }`}
    >
      <div className="flex gap-2">
        <span className="shrink-0 font-semibold text-slate-500">[{number}]</span>
        <div className="min-w-0 space-y-1">
          {url ? (
            <a href={url} target="_blank" rel="noopener noreferrer nofollow" className="font-medium break-words text-indigo-700 hover:underline">
              {title}
              <span className="sr-only"> (opens in a new tab)</span>
            </a>
          ) : (
            <p className="font-medium break-words text-slate-800">{title}</p>
          )}
          <p className="text-xs text-slate-500 break-words">
            {[host, sourceCategoryLabel[source.category] ?? 'Other source', sourceMethodLabel[source.method] ?? null, published ? `Published ${published}` : null, observed ? `Observed ${observed}` : null]
              .filter(Boolean)
              .join(' · ')}
          </p>
          {typeof source.text === 'string' && source.text.trim() && (
            <p className="text-xs leading-5 text-slate-700 break-words">
              <span className="font-medium text-slate-600">Excerpt: </span>
              {source.text}
            </p>
          )}
          {!url && <p className="text-xs text-slate-500">No safe link is available for this source.</p>}
        </div>
      </div>
    </li>
  )
}
