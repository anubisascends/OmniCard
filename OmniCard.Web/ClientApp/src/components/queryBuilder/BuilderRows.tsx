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
import PlaylistAddIcon from '@mui/icons-material/PlaylistAdd';
import type { SearchFieldDto, SearchSchemaDto } from '../../api/types';
import { SelectField } from '../SelectField';
import {
  allowsMany,
  defaultOp,
  fieldLabel,
  findField,
  newGroup,
  newRule,
  opLabel,
  opsFor,
  type QbGroup,
  type QbIssue,
  type QbNode,
  type QbRule,
} from './queryModel';
import { ValueEditor } from './ValueEditor';

/** Fields about this copy rather than the printing. */
const COPY_FIELDS = new Set(['condition', 'lang', 'location', 'lane', 'is', 'foil', 'tag', 'price', 'date']);

type FieldGroup = 'card' | 'copy' | 'game' | 'listing';

const groupOf = (f: SearchFieldDto): FieldGroup =>
  f.topLevelOnly ? 'listing' : f.kind === 'game' ? 'game' : COPY_FIELDS.has(f.canonical) ? 'copy' : 'card';

/** Edit callbacks shared by every row. */
export interface RowActions {
  replace: (id: string, next: QbNode | null) => void;
  move: (id: string, delta: -1 | 1) => void;
  duplicate: (id: string) => void;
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

  return (
    <Paper
      variant="outlined"
      sx={{
        p: 1.5,
        borderLeftWidth: 4,
        borderLeftColor: DEPTH_COLORS[depth % DEPTH_COLORS.length],
        bgcolor: depth % 2 ? 'action.hover' : 'background.paper',
      }}
    >
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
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
          <Typography variant="body2" color="text.secondary" sx={{ py: 1 }}>
            {isRoot ? t('search.builder.emptyRoot') : t('search.builder.emptyGroup')}
          </Typography>
        )}
        {group.children.map((child, i) => (
          <Box key={child.id}>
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
          </Box>
        ))}
      </Stack>

      {groupIssues.map((i) => (
        <Typography key={i.message} variant="caption" color="warning.main" sx={{ display: 'block', mt: 0.5 }}>
          {i.message}
        </Typography>
      ))}

      <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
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
