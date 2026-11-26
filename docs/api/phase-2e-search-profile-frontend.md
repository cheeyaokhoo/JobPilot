# Phase 2E.2 Search Profile Frontend Integration

The frontend consumes the existing Search Profile API (`GET`/`PUT /api/v1/search-profile`) without changes to the backend contract. See the Search Profile section of [API Contract Guidelines](api-contract-guidelines.md) for request and response fields.

## Screens

- `/search-profile` (authenticated users): a single page with four sections (Job preferences, Keywords, Preferred locations, Professional background), an Enabled/Disabled switch, and a sticky Save/Discard bar.
- Home page: a status card showing **Enabled**, **Disabled** or **Not configured** with a link to `/search-profile`. It does not show profile fields.
- Main navigation: a **Search profile** link for every signed-in user.

## Contract handling

- `GET` returning `404` (`SEARCH_PROFILE_NOT_FOUND`) means "Not configured". The page opens with backend defaults (enabled, `MYR`, `Monthly`), and the first save returns `201`.
- The flat `GET`/`PUT` response is mapped to a form model. Saving always sends the complete nested `PUT` body, because the endpoint fully replaces the profile and all child collections. No `UserId` or other ownership field is sent.
- After a save, the form is reset from the server response, which carries the server's trimming and normalization.
- Validation Problem Details keys (for example `jobPreferences.maximumSalary`, `keywords`, `locations`) are mapped to the matching fields or sections; unknown keys are shown in the page alert.
- `409` reloads the latest saved profile and keeps the user's unsaved edits on screen. There is no version or ETag, so saves are last-write-wins.

## Phase 2E.2 product decisions enforced by the UI

- Salary currency is always `MYR`. It is displayed, not selectable, and every save sends `MYR`.
- Locations are in Malaysia only (`countryCode: "MY"`). State offers suggestions for the 13 states and 3 federal territories, but free text is still accepted. A non-MY location created through the API is displayed and preserved on save and can be removed.
- The UI does not cap the number of keywords, skills or locations.

## Backend fixes found during live verification

- Replacing an existing profile with non-empty collections returned `409`. The store assigned IDs to new child rows itself, so EF Core issued `UPDATE` instead of `INSERT`. New child rows now use EF-generated keys. A regression test covers replacement with non-empty collections.
- `createdAt`/`updatedAt` were serialized without a UTC marker on SQLite, so browsers displayed them in the wrong timezone. The response now marks them as UTC (`Z`).

## Known gaps (deferred backend work)

- The API does not validate salary precision or size against the database column (`decimal(12,2)`), or experience precision (`decimal(4,1)`). The UI restricts salary to 2 decimal places up to 9,999,999,999.99 and experience to 0–60 with 1 decimal place, but the API remains unguarded.
- The PUT handler maps every `DbUpdateException` to `409 SEARCH_PROFILE_CONFLICT`, so a database failure other than a creation race would show as a conflict in the UI.
