# Query builder (visual search editor)

A button next to every search/filter bar opens a dialog that builds the search text by clicking:
nested AND/OR groups of rules (field ▸ operator ▸ value), NOT on any rule or group. **Apply only fills
the text box** — the user still runs the search. The field list follows the bar's game (top-bar game, or
the game the host bar passes) and the bar's **context**.

## Decisions (2026-12-03)

- Opening the builder on existing text parses it back into rows (server parse — the same
  `ScryfallQueryParser` the search uses). Anything unrecognised is kept, never dropped.
- Nested groups. Multi-value rules (`set` one of A, B) serialise as `(set:a or set:b)` and collapse back.
- On every query bar: the seven `SearchBox` hosts plus the Scan validation bar, lane rules and the binder
  foil rule. Buy list / kiosk / Add card / scan correction boxes are plain-text or split name/set/number
  boxes, not query syntax, so they don't get it.
- Contexts limit the fields: `collection` (default), `listings` (+ `channel:`/`status:`, top level only),
  `tagRule` / `laneRule` / `scanValidation` (strict — `TagRuleQueryValidator`), `catalog` (binder foil rule:
  printing fields only).

## Phases

### Phase 1 — the builder
- Fix: `price` and `date` were advertised in the syntax help but fell back to a name search. `date` is a SQL
  filter on the acquisition date (partial dates are ranges); `price` (market) runs in memory like
  market-price sorting.
- `SearchFieldDefinition.ValueKind` + `Choices`; DTO adds operators, value kind and choices.
- `GET /api/meta/search-fields?game=&context=`, `POST /api/search/parse`, `GET /api/search/values`
  (catalog value suggestions through the optional `ISearchValueSource` on game services).
- SPA `components/queryBuilder/`: dialog (full-screen on phones), nested group/rule editors, value pickers
  (sets, tags, locations, languages, conditions, rarities, colours, dates, money, choices), live text with
  direct editing, plain-English summary, per-row checks, Ctrl+Enter to apply.
- Help + i18n.

### Phase 2 — results and reuse (done 2026-12-03)
- Live preview: match count + first cards for the collection/listings contexts.
- Saved + recent queries in the builder (personal + admin-shared).
- Starter templates.
- Built: `QueryPreview` (600 ms settle; collection/location/listings/catalog), `QueryLibrary` + `templates.ts`,
  `SavedSearch` entity + migration `AddSavedSearches`, `SavedSearchService`, `/api/saved-searches`, recents recorded on
  Apply, saved/recent queries rewritten by `SetCodeChangeService`.

### Phase 3 — speed (done 2026-12-03)
- Autocomplete inside the search box itself (field names, then values from the same sources).
- Drag to reorder rows/groups; more keyboard shortcuts.
- Help screenshots.
- Built: `useQueryAutocomplete` + `completion.ts` + shared `useValueOptions` on SearchBox, scan validation, lane rules and
  the binder foil rule; native HTML5 drag (`BuilderTree`, `moveNodeTo`, drop before/after/inside); Alt+R/G/↑↓/C/Del/N/O;
  screenshots `search-autocomplete.png`, `search-query-builder.png`, `search-query-templates.png` (HelpDemo).
