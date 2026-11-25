import Button from '../../components/Button'
import FormField from '../../components/FormField'
import { MALAYSIAN_STATES, countryName } from '../labels'
import { LOCATION_PART_MAX_LENGTH, emptyLocation, type LocationDraft } from '../model'
import SectionCard, { type SectionProps } from './SectionCard'

const STATE_SUGGESTIONS_ID = 'sp-my-state-suggestions'

export default function LocationsSection({ form, update, errors }: SectionProps) {
  function change(key: string, patch: Partial<LocationDraft>) {
    update({ locations: form.locations.map((location) => (location.key === key ? { ...location, ...patch } : location)) })
  }

  function remove(key: string) {
    update({ locations: form.locations.filter((location) => location.key !== key) })
  }

  return (
    <SectionCard
      id="sp-locations"
      step={3}
      title="Preferred locations"
      description="Locations in Malaysia. Each needs a state or a city. A job in any listed location qualifies."
    >
      {errors.locations && <p className="text-sm text-red-700">{errors.locations}</p>}

      {form.locations.length === 0 ? (
        <p className="rounded-lg border border-dashed border-slate-300 px-4 py-4 text-sm text-slate-600">
          No restriction: jobs in any location are considered.
        </p>
      ) : (
        <ul className="space-y-3">
          {form.locations.map((location, index) => {
            const error = errors[`location:${location.key}`]
            const prefix = `sp-location-${location.key}`
            const position = `Location ${index + 1}`
            const isMalaysia = location.countryCode === 'MY'
            return (
              <li
                key={location.key}
                aria-label={position}
                className={`rounded-xl border p-4 ${error ? 'border-red-300 bg-red-50/40' : 'border-slate-200 bg-slate-50'}`}
              >
                <div className="flex items-center justify-between gap-3">
                  <p className="text-sm font-medium text-slate-700">{countryName(location.countryCode)}</p>
                  <Button size="sm" onClick={() => remove(location.key)} aria-label={`Remove ${position.toLowerCase()}`}>
                    Remove
                  </Button>
                </div>
                <div className="mt-3 grid gap-3 sm:grid-cols-2">
                  <FormField
                    id={`${prefix}-state`}
                    label="State"
                    list={isMalaysia ? STATE_SUGGESTIONS_ID : undefined}
                    autoComplete="off"
                    maxLength={LOCATION_PART_MAX_LENGTH}
                    placeholder="e.g. Selangor"
                    value={location.state}
                    onChange={(event) => change(location.key, { state: event.target.value })}
                    aria-invalid={error ? true : undefined}
                    aria-describedby={error ? `${prefix}-error` : undefined}
                  />
                  <FormField
                    id={`${prefix}-city`}
                    label="City"
                    autoComplete="off"
                    maxLength={LOCATION_PART_MAX_LENGTH}
                    placeholder="e.g. Petaling Jaya"
                    value={location.city}
                    onChange={(event) => change(location.key, { city: event.target.value })}
                    aria-invalid={error ? true : undefined}
                    aria-describedby={error ? `${prefix}-error` : undefined}
                  />
                </div>
                {error && (
                  <p id={`${prefix}-error`} className="mt-2 text-sm text-red-700">
                    {error}
                  </p>
                )}
              </li>
            )
          })}
        </ul>
      )}

      <datalist id={STATE_SUGGESTIONS_ID}>
        {MALAYSIAN_STATES.map((state) => (
          <option key={state} value={state} />
        ))}
      </datalist>

      <Button id="sp-add-location" onClick={() => update({ locations: [...form.locations, emptyLocation()] })}>
        Add location
      </Button>
    </SectionCard>
  )
}
