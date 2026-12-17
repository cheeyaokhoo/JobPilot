import { describe, expect, it } from 'vitest'
import { resolveRedirectTarget } from './RouteGuards'

describe('resolveRedirectTarget', () => {
  it('returns the preserved in-app destination including search and hash', () => {
    expect(resolveRedirectTarget({ from: { pathname: '/jobs', search: '?q=react', hash: '#top' } })).toBe(
      '/jobs?q=react#top',
    )
  })

  it.each([
    [null],
    [undefined],
    [{}],
    [{ from: { pathname: '/login', search: '', hash: '' } }],
    [{ from: { pathname: '/register', search: '', hash: '' } }],
    [{ from: { pathname: '//evil.example', search: '', hash: '' } }],
    [{ from: { pathname: 'https://evil.example', search: '', hash: '' } }],
  ])('falls back to the Daily Digest for %j', (state) => {
    expect(resolveRedirectTarget(state)).toBe('/daily-digest')
  })
})
