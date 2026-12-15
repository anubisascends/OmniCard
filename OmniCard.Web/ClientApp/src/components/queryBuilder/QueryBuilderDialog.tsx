import { Fragment, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import KeyboardIcon from '@mui/icons-material/Keyboard';
import { api } from '../../api/client';
import type { SearchContext } from '../../api/types';
import { useIsPhone } from '../../lib/responsive';
import { BuilderTree, type RowActions } from './BuilderRows';
import { QueryLibrary } from './QueryLibrary';
import { QueryPreview, type PreviewScope } from './QueryPreview';
import {
  addNear,
  duplicateNode,
  emptyRoot,
  findNode,
  fromDto,
  moveNode,
  moveNodeTo,
  newGroup,
  newRule,
  parentOf,
  serialize,
  summarize,
  updateNode,
  validate,
  type QbGroup,
} from './queryModel';

/** The builder's keys, as shown in its keyboard tooltip (labels: search.builder.shortcuts.<id>). */
const SHORTCUTS: [string, string][] = [
  ['Alt+R', 'addRule'],
  ['Alt+G', 'addGroup'],
  ['Alt+↑ / ↓', 'move'],
  ['Alt+C', 'duplicate'],
  ['Alt+Del', 'remove'],
  ['Alt+N', 'not'],
  ['Alt+O', 'allAny'],
  ['Ctrl+Enter', 'apply'],
];

/**
 * The visual query builder: nested ALL/ANY groups of field ▸ operator ▸ value rows that write the search
 * text. The text box underneath shows that text as it's built and can be edited directly — the rows follow
 * it. Apply only hands the text back to the search bar; running the search stays the bar's job.
 */
export function QueryBuilderDialog({
  open,
  initialQuery,
  game,
  context,
  previewScope,
  onApply,
  onClose,
}: {
  open: boolean;
  initialQuery: string;
  game: string | undefined;
  context: SearchContext;
  /** Narrow the preview to one location (a location page's own search box). */
  previewScope?: PreviewScope;
  onApply: (query: string) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const phone = useIsPhone();
  const [root, setRoot] = useState<QbGroup>(emptyRoot);
  const [text, setText] = useState(initialQuery);
  const [loading, setLoading] = useState(false);
  const [parseError, setParseError] = useState<string | null>(null);
  const [serverIssues, setServerIssues] = useState<string[]>([]);
  // True while the text was typed and the rows haven't caught up yet.
  const [textPending, setTextPending] = useState(false);
  const parseSeq = useRef(0);
  // The bar's text is read into rows once; a later schema refetch must not wipe the edits.
  const started = useRef(false);

  const { data: schema } = useQuery({
    queryKey: ['searchFields', game ?? 'all', context],
    queryFn: () => api.searchFields(game, context),
    staleTime: 5 * 60 * 1000,
    enabled: open,
  });

  /** Read text into rows with the server's parser (the same one the search uses). */
  const parseInto = useCallback(
    async (query: string) => {
      const seq = ++parseSeq.current;
      if (!query.trim()) {
        setRoot(emptyRoot());
        setServerIssues([]);
        setTextPending(false);
        setParseError(null);
        return;
      }
      try {
        const result = await api.searchParse(game, context, query);
        if (seq !== parseSeq.current) return;
        setRoot(fromDto(result.tree, schema));
        setServerIssues(result.issues);
        setParseError(null);
      } catch (e) {
        if (seq === parseSeq.current) setParseError((e as Error).message);
      } finally {
        if (seq === parseSeq.current) setTextPending(false);
      }
    },
    [game, context, schema],
  );

  // Opening: read the bar's text into rows once the field list is in.
  useEffect(() => {
    if (!open || !schema || started.current) return;
    started.current = true;
    setText(initialQuery);
    setLoading(true);
    void parseInto(initialQuery).finally(() => setLoading(false));
    // Once, when the field list first arrives — not on every parseInto identity change.
  }, [open, schema]);

  // Typing in the text box: re-read the rows after a pause.
  useEffect(() => {
    if (!textPending) return;
    const timer = window.setTimeout(() => void parseInto(text), 400);
    return () => window.clearTimeout(timer);
  }, [text, textPending, parseInto]);

  // Rule bars: re-check the built text with the bar's own validator after a pause.
  useEffect(() => {
    if (!open || !schema?.strict || textPending) return;
    const timer = window.setTimeout(() => {
      if (!text.trim()) return setServerIssues([]);
      api
        .searchParse(game, context, text)
        .then((r) => setServerIssues(r.issues))
        .catch(() => undefined);
    }, 500);
    return () => window.clearTimeout(timer);
  }, [open, schema?.strict, text, textPending, game, context]);

  /** A row edit: new rows, and the text written from them. */
  const editRows = useCallback(
    (next: QbGroup) => {
      parseSeq.current++; // a pending text parse must not overwrite this edit
      setTextPending(false);
      setRoot(next);
      setText(serialize(next, schema));
    },
    [schema],
  );

  const actions: RowActions = useMemo(
    () => ({
      replace: (id, node) => editRows(updateNode(root, id, node)),
      move: (id, delta) => editRows(moveNode(root, id, delta)),
      duplicate: (id) => editRows(duplicateNode(root, id)),
      moveTo: (id, targetId, pos) => editRows(moveNodeTo(root, id, targetId, pos)),
    }),
    [root, editRows],
  );

  // ---- keyboard: the row the user is in, and Alt shortcuts that work on it
  const rowsRef = useRef<HTMLDivElement | null>(null);
  const focusedId = useRef<string | null>(null);
  const [focusRequest, setFocusRequest] = useState<string | null>(null);

  // After a shortcut, put the focus on the row it made or moved (a condition's field, a group's NOT).
  useEffect(() => {
    if (!focusRequest) return;
    const frame = window.requestAnimationFrame(() => {
      const row = rowsRef.current?.querySelector<HTMLElement>(`[data-qb-node="${focusRequest}"]`);
      const target = row?.dataset.qbKind === 'rule' ? row.querySelector<HTMLElement>('input') : row?.querySelector<HTMLElement>('button');
      target?.focus();
      setFocusRequest(null);
    });
    return () => window.cancelAnimationFrame(frame);
  }, [focusRequest, root]);

  /** Alt+key shortcuts on the focused row; true when the key was one. */
  const rowShortcut = (code: string): boolean => {
    const id = focusedId.current && findNode(root, focusedId.current) ? focusedId.current : null;
    const node = id ? findNode(root, id) : undefined;
    const isRoot = node?.id === root.id;
    switch (code) {
      case 'KeyR': {
        const rule = newRule();
        editRows(addNear(root, id, rule));
        setFocusRequest(rule.id);
        return true;
      }
      case 'KeyG': {
        const group = newGroup();
        editRows(addNear(root, id, group));
        setFocusRequest(group.children[0].id);
        return true;
      }
      case 'ArrowUp':
      case 'ArrowDown':
        if (!node || isRoot) return false;
        editRows(moveNode(root, node.id, code === 'ArrowUp' ? -1 : 1));
        setFocusRequest(node.id);
        return true;
      case 'KeyC':
        if (!node || isRoot) return false;
        editRows(duplicateNode(root, node.id));
        return true;
      case 'Delete':
      case 'Backspace': {
        if (!node || isRoot) return false;
        const parent = parentOf(root, node.id);
        const at = parent?.children.findIndex((c) => c.id === node.id) ?? -1;
        const next = parent?.children[at + 1] ?? parent?.children[at - 1] ?? parent;
        editRows(updateNode(root, node.id, null));
        if (next) setFocusRequest(next.id);
        return true;
      }
      case 'KeyN':
        if (!node) return false;
        editRows(updateNode(root, node.id, { ...node, negated: !node.negated }));
        setFocusRequest(node.id);
        return true;
      case 'KeyO': {
        const group = node?.type === 'group' ? node : node ? parentOf(root, node.id) : root;
        if (!group || group.type !== 'group') return false;
        editRows(updateNode(root, group.id, { ...group, combinator: group.combinator === 'and' ? 'or' : 'and' }));
        if (node) setFocusRequest(node.id);
        return true;
      }
      default:
        return false;
    }
  };

  /** Load a template / saved / recent search: the text, then the rows read from it. */
  const loadQuery = (query: string) => {
    setText(query);
    setTextPending(true);
    void parseInto(query);
  };

  const issues = useMemo(() => validate(root, schema, t), [root, schema, t]);
  const errors = issues.filter((i) => i.level === 'error').length + serverIssues.length;
  const summary = useMemo(() => summarize(root, schema, t), [root, schema, t]);

  const apply = () => {
    const query = text.trim();
    onApply(query);
    // Remembered for the Recent list; a failure here mustn't stop the apply.
    if (query) void api.recentSearchRecord(context, game, query).catch(() => undefined);
    onClose();
  };

  return (
    <Dialog
      open={open}
      onClose={onClose}
      fullWidth
      maxWidth="xl"
      fullScreen={phone}
      onKeyDown={(e) => {
        // The dialog sits inside the search box's React tree: keys must not reach the box's own handlers
        // (Enter runs Validate on the Scan page, Esc leaves the binder's foil rule box).
        e.stopPropagation();
        if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
          e.preventDefault();
          apply();
        }
      }}
      onKeyDownCapture={(e) => {
        // Alt shortcuts first, before a focused dropdown takes Alt+↑/↓ for itself. Not from a dialog opened
        // on top (Save search), which is outside this one's DOM.
        if (!e.altKey || e.ctrlKey || e.metaKey || loading || !schema) return;
        if (!e.currentTarget.contains(e.target as Node)) return;
        if (rowShortcut(e.code)) {
          e.preventDefault();
          e.stopPropagation();
        }
      }}
      onKeyUp={(e) => e.stopPropagation()}
    >
      <DialogTitle sx={{ display: 'flex', alignItems: 'center', gap: 1, pr: 6 }}>
        {t('search.builder.title')}
        <Chip size="small" label={game ?? t('search.builder.allGames')} />
        {context !== 'collection' && <Chip size="small" variant="outlined" label={t(`search.builder.contexts.${context}`)} />}
        <IconButton aria-label={t('common.actions.close')} onClick={onClose} sx={{ position: 'absolute', right: 8, top: 8 }}>
          <CloseIcon />
        </IconButton>
      </DialogTitle>
      <DialogContent dividers>
        {loading || !schema ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 4 }}>
            <CircularProgress />
          </Box>
        ) : (
          <Stack spacing={2}>
            <QueryLibrary context={context} game={game} schema={schema} query={text} onLoad={loadQuery} />
            {schema.strict && (
              <Alert severity="info" variant="outlined">
                {t(context === 'pricingRule' ? 'search.builder.strictHintPricing' : 'search.builder.strictHint')}
              </Alert>
            )}
            <Stack direction={{ xs: 'column', lg: 'row' }} spacing={2} alignItems="flex-start">
              <Stack spacing={2} sx={{ flex: 1, minWidth: 0, width: '100%' }}>
                <Box
                  ref={rowsRef}
                  onFocus={(e) => {
                    const row = (e.target as HTMLElement).closest<HTMLElement>('[data-qb-node]');
                    focusedId.current = row?.dataset.qbNode ?? null;
                  }}
                >
                  <BuilderTree root={root} schema={schema} game={game} issues={issues} actions={actions} />
                </Box>

                <Divider />

                <Box>
                  <Typography variant="subtitle2" gutterBottom>
                    {t('search.builder.queryText')}
                  </Typography>
                  <TextField
                    fullWidth
                    multiline
                    minRows={2}
                    value={text}
                    placeholder={t('search.builder.queryTextPlaceholder')}
                    onChange={(e) => {
                      setText(e.target.value);
                      setTextPending(true);
                    }}
                    InputProps={{ sx: { fontFamily: 'monospace' } }}
                    helperText={textPending ? t('search.builder.readingText') : t('search.builder.queryTextHint')}
                  />
                  {parseError && (
                    <Alert severity="error" sx={{ mt: 1 }}>
                      {parseError}
                    </Alert>
                  )}
                </Box>

                <Box>
                  <Typography variant="subtitle2" gutterBottom>
                    {t('search.builder.summaryTitle')}
                  </Typography>
                  <Typography variant="body2" color={summary ? 'text.primary' : 'text.secondary'}>
                    {summary || t('search.builder.summaryEmpty')}
                  </Typography>
                </Box>

                {serverIssues.length > 0 && (
                  <Alert severity="error">
                    {serverIssues.map((i) => (
                      <div key={i}>{i}</div>
                    ))}
                  </Alert>
                )}
              </Stack>
              <Box
                sx={{
                  width: { xs: '100%', lg: 340 },
                  flexShrink: 0,
                  position: { lg: 'sticky' },
                  top: { lg: 0 },
                  p: 1.5,
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: 1,
                }}
              >
                <QueryPreview
                  query={text}
                  game={game}
                  context={context}
                  scope={previewScope}
                  blocked={errors > 0 || !!parseError}
                />
              </Box>
            </Stack>
          </Stack>
        )}
      </DialogContent>
      <DialogActions sx={{ flexWrap: 'wrap', gap: 1 }}>
        <Button onClick={() => editRows(emptyRoot())} disabled={!text.trim()}>
          {t('search.builder.clearAll')}
        </Button>
        {!phone && (
          <Tooltip
            title={
              <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: 'auto 1fr', columnGap: 1.5, rowGap: 0.25 }}>
                {SHORTCUTS.map(([keys, id]) => (
                  <Fragment key={id}>
                    <Box component="dt" sx={{ fontFamily: 'monospace', fontWeight: 600 }}>
                      {keys}
                    </Box>
                    <Box component="dd" sx={{ m: 0 }}>
                      {t(`search.builder.shortcuts.${id}`)}
                    </Box>
                  </Fragment>
                ))}
              </Box>
            }
          >
            <IconButton size="small" aria-label={t('search.builder.shortcuts.title')}>
              <KeyboardIcon fontSize="small" />
            </IconButton>
          </Tooltip>
        )}
        <Box sx={{ flex: 1 }} />
        {errors > 0 && (
          <Typography variant="body2" color="error.main">
            {t('search.builder.problemCount', { count: errors })}
          </Typography>
        )}
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Tooltip title={t('search.builder.applyHint')}>
          <Button variant="contained" onClick={apply} disabled={loading}>
            {t('search.builder.apply')}
          </Button>
        </Tooltip>
      </DialogActions>
    </Dialog>
  );
}
