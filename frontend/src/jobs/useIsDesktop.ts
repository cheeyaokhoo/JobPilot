import { useEffect, useState } from 'react'

const DESKTOP_QUERY = '(min-width: 1024px)'

/** True on the two-panel (lg) layout. Falls back to the single-column layout when matchMedia is unavailable. */
export function useIsDesktop(): boolean {
  const media = typeof window !== 'undefined' && typeof window.matchMedia === 'function' ? window.matchMedia(DESKTOP_QUERY) : null
  const [matches, setMatches] = useState(() => media?.matches ?? false)
  useEffect(() => {
    if (!media) return
    const update = () => setMatches(media.matches)
    update()
    media.addEventListener('change', update)
    return () => media.removeEventListener('change', update)
    // The media query string is constant.
  }, [])
  return matches
}
