import { createContext, useContext, useMemo, useState, type DragEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Box,
  Button,
  IconButton,
  ListSubheader,
  MenuItem,
  Paper,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import DragIndicatorIcon from '@mui/icons-material/DragIndicator';
import PlaylistAddIcon from '@mui/icons-material/PlaylistAdd';
import type { SearchFieldDto, SearchSchemaDto } from '../../api/types';
import { SelectField } from '../SelectField';
import {
  allowsMany,
  defaultOp,
  fieldLabel,
  findField,
  isWithin,
  newGroup,
  newRule,
  opLabel,
  opsFor,
  type DropPosition,
  type QbGroup,
  type QbIssue,
  type QbNode,
  type QbRule,
} from './queryModel';
import { ValueEditor } from './ValueEditor';

/** Fields about this copy rather than the printing. */
const COPY_FIELDS = new Set(['condition', 'lang', 'location', 'site', 'lane', 'is', 'foil', 'tag', 'price', 'date']);

type FieldGroup = 'card' | 'copy' | 'game' | 'listing';

const groupOf = (f: SearchFieldDto): FieldGroup =>
  f.topLevelOnly ? 'listing' : f.kind === 'game' ? 'game' : COPY_FIELDS.has(f.canonical) ? 'copy' : 'card';

/** Edit callbacks shared by every row. */
export interface RowActions {
  replace: (id: string, next: QbNode | null) => void;
  move: (id: string, delta: -1 | 1) => void;
  duplicate: (id: string) => void;
  /** Drag and drop: put a node before / after another, or at the end of a group. */
  moveTo: (id: string, targetId: string, pos: DropPosition) => void;
}

// ---------------------------------------------------------------- drag and drop

interface DropTarget {
  id: string;
  pos: DropPosition;
}

interface DndState {
  dragId: string | null;
  target: DropTarget | null;
  start: (id: string) => void;
  over: (target: DropTarget) => void;
  drop: () => void;
  end: () => void;
}

const Dnd = createContext<DndState | null>(null);

/**
 * The whole tree of rows: the root group, plus the drag-and-drop state every row shares. Rows are dragged
 * by their handle and dropped before / after another row, or onto a group's bottom bar to go to its end.
 */
export function BuilderTree({
  root,
  schema,
  game,
  issues,
  actions,
}: {
  root: QbGroup;
  schema: SearchSchemaDto | undefined;
  game: string | undefined;
  issues: QbIssue[];
  actions: RowActions;
}) {
  const [dragId, setDragId] = useState<string | null>(null);
  const [target, setTarget] = useState<DropTarget | null>(null);
  const dnd = useMemo<DndState>(
    () => ({
      dragId,
      target,
      start: (id) => setDragId(id),
      // A node can't go into itself or one of its own groups.
      over: (next) => {
        const allowed = dragId !== null && !isWithin(root, next.id, dragId);
        const value = allowed ? next : null;
        setTarget((cur) => (cur?.id === value?.id && cur?.pos === value?.pos ? cur : value));
      },
      drop: () => {
        if (dragId && target) actions.moveTo(dragId, target.id, target.pos);
        setDragId(null);
        setTarget(null);
      },
      end: () => {
        setDragId(null);
        setTarget(null);
      },
    }),
    [dragId, target, root, actions],
  );
  return (
    <Dnd.Provider value={dnd}>
      <GroupEditor group={root} depth={0} index={0} siblings={1} schema={schema} game={game} issues={issues} actions={actions} />
    </Dnd.Provider>
  );
}

const useDnd = () => useContext(Dnd);

/** A child row's slot: a drop target for "before" (top half) / "after" (bottom half), with a marker line. */
function DropSlot({ id, kind, children }: { id: string; kind: 'rule' | 'group'; children: ReactNode }) {
  const dnd = useDnd();
  const pos = dnd?.target?.id === id ? dnd.target.pos : null;
  const onDragOver = (e: DragEvent<HTMLDivElement>) => {
    if (!dnd?.dragId) return;
    e.preventDefault();
    e.stopPropagation();
    e.dataTransfer.dropEffect = 'move';
    const rect = e.currentTarget.getBoundingClientRect();
    dnd.over({ id, pos: e.clientY < rect.top + rect.height / 2 ? 'before' : 'after' });
  };
  return (
    <Box
      data-qb-node={id}
      data-qb-kind={kind}
      onDragOver={onDragOver}
      onDrop={(e) => {
        if (!dnd?.dragId) return;
        e.preventDefault();
        e.stopPropagation();
        dnd.drop();
      }}
      sx={{ position: 'relative', opacity: dnd?.dragId === id ? 0.4 : 1 }}
    >
      {children}
      {pos && pos !== 'inside' && (
        <Box
          sx={{
            position: 'absolute',
            left: 0,
            right: 0,
            height: 3,
            borderRadius: 1,
            bgcolor: 'primary.main',
            pointerEvents: 'none',
            ...(pos === 'before' ? { top: -4 } : { bottom: -4 }),
          }}
        />
      )}
    </Box>
  );
}

/** The grip a row or group is dragged by. */
function DragHandle({ id }: { id: string }) {
  const { t } = useTranslation();
  const dnd = useDnd();
  return (
    <Tooltip title={t('search.builder.dragToMove')}>
      <Box
        draggable
        aria-label={t('search.builder.dragToMove')}
        onDragStart={(e) => {
          e.dataTransfer.effectAllowed = 'move';
          e.dataTransfer.setData('text/plain', id);
          const row = e.currentTarget.closest(`[data-qb-node="${id}"]`);
          if (row) e.dataTransfer.setDragImage(row, 12, 12);
          dnd?.start(id);
        }}
        onDragEnd={() => dnd?.end()}
        sx={{ display: 'flex', alignItems: 'center', cursor: 'grab', color: 'text.secondary', '&:active': { cursor: 'grabbing' } }}
      >
        <DragIndicatorIcon fontSize="small" />
      </Box>
    </Tooltip>
  );
}

const DEPTH_COLORS = ['primary.main', 'secondary.main', 'success.main', 'warning.main', 'info.main'];

/** A group: ALL/ANY switch, NOT, its rows, and buttons to add a condition or a nested group. */
export function GroupEditor({
  group,
  depth,
  index,
  siblings,
  schema,
  game,
  issues,
  actions,
}: {
  group: QbGroup;
  depth: number;
  index: number;
  siblings: number;
  schema: SearchSchemaDto | undefined;
  game: string | undefined;
  issues: QbIssue[];
  actions: RowActions;
}) {
  const { t } = useTranslation();
  const isRoot = depth === 0;
  const set = (patch: Partial<QbGroup>) => actions.replace(group.id, { ...group, ...patch });
  const add = (node: QbNode) => set({ children: [...group.children, node] });
  const groupIssues = issues.filter((i) => i.id === group.id);
  const dnd = useDnd();
  const dropInside = dnd?.target?.id === group.id && dnd.target.pos === 'inside';
  // The group's bottom bar (and its "empty" line) take a dragged row to the group's end.
  const insideTarget = {
    onDragOver: (e: DragEvent<HTMLElement>) => {
      if (!dnd?.dragId) return;
      e.preventDefault();
      e.stopPropagation();
      e.dataTransfer.dropEffect = 'move';
      dnd.over({ id: group.id, pos: 'inside' });
    },
    onDrop: (e: DragEvent<HTMLElement>) => {
      if (!dnd?.dragId) return;
      e.preventDefault();
      e.stopPropagation();
      dnd.drop();
    },
  };

  return (
    <Paper
      variant="outlined"
      {...(isRoot ? { 'data-qb-node': group.id, 'data-qb-kind': 'group' } : {})}
      sx={{
        outline: dropInside ? '2px dashed' : 'none',
        outlineColor: 'primary.main',
        p: 1.5,
        borderLeftWidth: 4,
        borderLeftColor: DEPTH_COLORS[depth % DEPTH_COLORS.length],
        bgcolor: depth % 2 ? 'action.hover' : 'background.paper',
      }}
    >
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
        {!isRoot && <DragHandle id={group.id} />}
        <ToggleButton
          size="small"
          value="not"
          selected={group.negated}
          color="error"
          onChange={() => set({ negated: !group.negated })}
          aria-label={t('search.builder.notGroup')}
        >
          <Tooltip title={t('search.builder.notGroupHint')}>
            <span>{t('search.builder.not')}</span>
          </Tooltip>
        </ToggleButton>
        <Typography variant="body2">{t('search.builder.match')}</Typography>
        <ToggleButtonGroup
          size="small"
          exclusive
          color="primary"
          value={group.combinator}
          onChange={(_, v: 'and' | 'or' | null) => v && set({ combinator: v })}
        >
          <ToggleButton value="and">{t('search.builder.all')}</ToggleButton>
          <ToggleButton value="or">{t('search.builder.any')}</ToggleButton>
        </ToggleButtonGroup>
        <Typography variant="body2" color="text.secondary">
          {t('search.builder.ofThese')}
        </Typography>
        <Box sx={{ flex: 1 }} />
        {!isRoot && (
          <NodeButtons id={group.id} index={index} siblings={siblings} actions={actions} kind="group" />
        )}
      </Stack>

      <Stack spacing={1}>
        {group.children.length === 0 && (
          <Typography variant="body2" color="text.secondary" sx={{ py: 1 }} {...insideTarget}>
            {isRoot ? t('search.builder.emptyRoot') : t('search.builder.emptyGroup')}
          </Typography>
        )}
        {group.children.map((child, i) => (
          <DropSlot key={child.id} id={child.id} kind={child.type}>
            {i > 0 && (
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', pl: 1, mb: 0.5, fontWeight: 600 }}>
                {group.combinator === 'or' ? t('search.builder.summary.or') : t('search.builder.summary.and')}
              </Typography>
            )}
            {child.type === 'group' ? (
              <GroupEditor
                group={child}
                depth={depth + 1}
                index={i}
                siblings={group.children.length}
                schema={schema}
                game={game}
                issues={issues}
                actions={actions}
              />
            ) : (
              <RuleEditor
                rule={child}
                index={i}
                siblings={group.children.length}
                schema={schema}
                game={game}
                issues={issues.filter((x) => x.id === child.id)}
                actions={actions}
              />
            )}
          </DropSlot>
        ))}
      </Stack>

      {groupIssues.map((i) => (
        <Typography key={i.message} variant="caption" color="warning.main" sx={{ display: 'block', mt: 0.5 }}>
          {i.message}
        </Typography>
      ))}

      <Stack direction="row" spacing={1} sx={{ mt: 1, borderRadius: 1, bgcolor: dropInside ? 'action.selected' : undefined }} {...insideTarget}>
        <Button size="small" startIcon={<AddIcon />} onClick={() => add(newRule())}>
          {t('search.builder.addRule')}
        </Button>
        <Button size="small" startIcon={<PlaylistAddIcon />} onClick={() => add(newGroup())}>
          {t('search.builder.addGroup')}
        </Button>
      </Stack>
    </Paper>
  );
}

/** One condition: NOT ▸ field ▸ operator ▸ value, with its problems underneath. */
function RuleEditor({
  rule,
  index,
  siblings,
  schema,
  game,
  issues,
  actions,
}: {
  rule: QbRule;
  index: number;
  siblings: number;
  schema: SearchSchemaDto | undefined;
  game: string | undefined;
  issues: QbIssue[];
  actions: RowActions;
}) {
  const { t } = useTranslation();
  const field = findField(schema, rule.field);
  const set = (patch: Partial<QbRule>) => actions.replace(rule.id, { ...rule, ...patch });
  const hasError = issues.some((i) => i.level === 'error');

  const changeField = (name: string) => {
    const next = findField(schema, name);
    const kindChanged = next?.valueKind !== field?.valueKind;
    const op = next && next.ops.includes(rule.op) && !kindChanged ? rule.op : defaultOp(next);
    set({ field: name, op, values: kindChanged ? [''] : rule.values });
  };

  const changeOp = (op: string) =>
    set({ op, values: allowsMany(field, op) ? rule.values : rule.values.slice(0, 1) });

  return (
    <Box>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <DragHandle id={rule.id} />
        <ToggleButton
          size="small"
          value="not"
          selected={rule.negated}
          color="error"
          onChange={() => set({ negated: !rule.negated })}
          aria-label={t('search.builder.notRule')}
        >
          <Tooltip title={t('search.builder.notRuleHint')}>
            <span>{t('search.builder.not')}</span>
          </Tooltip>
        </ToggleButton>
        <FieldPicker schema={schema} value={rule.field} onChange={changeField} />
        <SelectField
          size="small"
          label={t('search.builder.operator')}
          value={rule.op}
          onChange={(e) => changeOp(String(e.target.value))}
          sx={{ width: 170 }}
        >
          {opsFor(field, rule.op).map((op) => (
            <MenuItem key={op} value={op}>
              {opLabel(t, op, field?.valueKind)}
            </MenuItem>
          ))}
        </SelectField>
        <ValueEditor
          key={`${rule.field}|${field?.valueKind ?? ''}`}
          field={field}
          fieldName={rule.field}
          op={rule.op}
          values={rule.values}
          game={game}
          error={hasError}
          onChange={(values) => set({ values })}
          onOpChange={(op) => set({ op })}
        />
        <NodeButtons id={rule.id} index={index} siblings={siblings} actions={actions} kind="rule" />
      </Stack>
      {field?.description && (
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', pl: 1, mt: 0.25 }}>
          {field.description}
        </Typography>
      )}
      {issues.map((i) => (
        <Typography
          key={i.message}
          variant="caption"
          color={i.level === 'error' ? 'error.main' : 'warning.main'}
          sx={{ display: 'block', pl: 1 }}
        >
          {i.message}
        </Typography>
      ))}
    </Box>
  );
}

/** Field dropdown, grouped: the printing, this copy, the game's own fields, listing tokens. */
function FieldPicker({
  schema,
  value,
  onChange,
}: {
  schema: SearchSchemaDto | undefined;
  value: string;
  onChange: (name: string) => void;
}) {
  const { t } = useTranslation();
  // foil: is the old spelling of is:foil — only offered when a query already uses it.
  const fields = (schema?.fields ?? []).filter((f) => f.canonical !== 'foil' || value === 'foil');
  const order: FieldGroup[] = ['card', 'copy', 'game', 'listing'];
  const known = fields.some((f) => f.canonical === value);
  return (
    <SelectField
      size="small"
      label={t('search.builder.field')}
      value={value}
      onChange={(e) => onChange(String(e.target.value))}
      sx={{ width: 190 }}
    >
      {!known && (
        <MenuItem value={value}>
          {t('search.builder.unknownFieldOption', { field: value })}
        </MenuItem>
      )}
      {order.flatMap((g) => {
        const inGroup = fields.filter((f) => groupOf(f) === g);
        if (inGroup.length === 0) return [];
        return [
          <ListSubheader key={`h-${g}`}>{t(`search.builder.fieldGroups.${g}`)}</ListSubheader>,
          ...inGroup.map((f) => (
            <MenuItem key={f.canonical} value={f.canonical}>
              {fieldLabel(t, f.canonical)}
            </MenuItem>
          )),
        ];
      })}
    </SelectField>
  );
}

/** Move up / down, duplicate, delete. */
function NodeButtons({
  id,
  index,
  siblings,
  actions,
  kind,
}: {
  id: string;
  index: number;
  siblings: number;
  actions: RowActions;
  kind: 'rule' | 'group';
}) {
  const { t } = useTranslation();
  return (
    <Stack direction="row" spacing={0} sx={{ ml: 'auto' }}>
      <Tooltip title={t('search.builder.moveUp')}>
        <span>
          <IconButton size="small" disabled={index === 0} onClick={() => actions.move(id, -1)} aria-label={t('search.builder.moveUp')}>
            <ArrowUpwardIcon fontSize="small" />
          </IconButton>
        </span>
      </Tooltip>
      <Tooltip title={t('search.builder.moveDown')}>
        <span>
          <IconButton
            size="small"
            disabled={index >= siblings - 1}
            onClick={() => actions.move(id, 1)}
            aria-label={t('search.builder.moveDown')}
          >
            <ArrowDownwardIcon fontSize="small" />
          </IconButton>
        </span>
      </Tooltip>
      <Tooltip title={t('search.builder.duplicate')}>
        <IconButton size="small" onClick={() => actions.duplicate(id)} aria-label={t('search.builder.duplicate')}>
          <ContentCopyIcon fontSize="small" />
        </IconButton>
      </Tooltip>
      <Tooltip title={kind === 'group' ? t('search.builder.removeGroup') : t('search.builder.removeRule')}>
        <IconButton
          size="small"
          onClick={() => actions.replace(id, null)}
          aria-label={kind === 'group' ? t('search.builder.removeGroup') : t('search.builder.removeRule')}
        >
          <DeleteOutlineIcon fontSize="small" />
        </IconButton>
      </Tooltip>
    </Stack>
  );
}
