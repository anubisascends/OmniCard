import type { TFunction } from 'i18next';
import type { SearchFieldDto, SearchNodeDto, SearchSchemaDto, SearchValueKind } from '../../api/types';

/** One condition: field ▸ operator ▸ value(s). Several values mean "any of them" (an OR). */
export interface QbRule {
  type: 'rule';
  id: string;
  field: string;
  op: string;
  values: string[];
  negated: boolean;
}

/** A group of conditions joined by AND or OR, optionally negated. The root is always a group. */
export interface QbGroup {
  type: 'group';
  id: string;
  combinator: 'and' | 'or';
  negated: boolean;
  children: QbNode[];
}

export type QbNode = QbRule | QbGroup;

let seq = 0;
export const newId = () => `qb${++seq}`;

export const emptyRoot = (): QbGroup => ({ type: 'group', id: newId(), combinator: 'and', negated: false, children: [] });

export const newRule = (field = 'name', op = ':'): QbRule => ({
  type: 'rule',
  id: newId(),
  field,
  op,
  values: [''],
  negated: false,
});

export const newGroup = (): QbGroup => ({
  type: 'group',
  id: newId(),
  combinator: 'and',
  negated: false,
  children: [newRule()],
});

/** Value kinds whose editor is a pick list — ":" and "=" mean the same to the user ("is"). */
const LIST_KINDS: ReadonlySet<SearchValueKind> = new Set([
  'set',
  'rarity',
  'condition',
  'language',
  'flag',
  'boolean',
  'choice',
  'tag',
]);

/** Kinds where a rule may hold several values ("is any of"). */
const MULTI_KINDS: ReadonlySet<SearchValueKind> = new Set([...LIST_KINDS, 'text', 'location', 'site']);

export const isListKind = (kind: SearchValueKind) => LIST_KINDS.has(kind);

/** Whether a rule with this field + operator may hold several values. */
export function allowsMany(field: SearchFieldDto | undefined, op: string): boolean {
  if (!field || field.valueKind === 'boolean') return false;
  return MULTI_KINDS.has(field.valueKind) && (op === ':' || op === '=');
}

export function findField(schema: SearchSchemaDto | undefined, name: string): SearchFieldDto | undefined {
  return schema?.fields.find((f) => f.canonical === name);
}

/** The operators a rule's field offers, keeping the rule's own even if the editor would hide it. */
export function opsFor(field: SearchFieldDto | undefined, current?: string): string[] {
  const ops = field?.ops?.length ? [...field.ops] : [':', '=', '!='];
  // For pick lists and numbers, ":" and "=" read the same; offer one.
  const kind = field?.valueKind;
  const shown =
    kind && (isListKind(kind) || kind === 'number' || kind === 'money' || kind === 'date')
      ? ops.filter((o) => o !== '=')
      : ops;
  if (current && !shown.includes(current)) shown.push(current);
  return shown;
}

/** The operator a field starts with. */
export const defaultOp = (field: SearchFieldDto | undefined) =>
  field?.ops?.includes(':') ? ':' : (field?.ops?.[0] ?? ':');

// ---------------------------------------------------------------- tree ⇄ text

/** A parsed search (server tree) as builder rows. Anything the parser understood fits; nothing is dropped. */
export function fromDto(node: SearchNodeDto | null, schema: SearchSchemaDto | undefined): QbGroup {
  if (!node) return emptyRoot();
  const converted = convert(node, schema);
  const root: QbGroup =
    converted.type === 'group' && !converted.negated
      ? converted
      : { type: 'group', id: newId(), combinator: 'and', negated: false, children: [converted] };
  mergeTopLevelTokens(root, schema);
  return root;
}

function convert(node: SearchNodeDto, schema: SearchSchemaDto | undefined): QbNode {
  switch (node.kind) {
    case 'field':
      return {
        type: 'rule',
        id: newId(),
        field: node.field ?? 'name',
        op: node.op ?? ':',
        values: [node.value ?? ''],
        negated: node.negated,
      };
    case 'not': {
      const inner = convert(node.children?.[0] ?? { kind: 'and', negated: false, children: [] }, schema);
      return { ...inner, negated: !inner.negated };
    }
    default: {
      const group: QbGroup = {
        type: 'group',
        id: newId(),
        combinator: node.kind === 'or' ? 'or' : 'and',
        negated: false,
        children: (node.children ?? []).map((c) => convert(c, schema)),
      };
      return collapseAnyOf(group, schema) ?? group;
    }
  }
}

/** `(set:a or set:b)` reads back as one "set is any of a, b" rule. */
function collapseAnyOf(group: QbGroup, schema: SearchSchemaDto | undefined): QbRule | null {
  if (group.combinator !== 'or' || group.children.length < 2) return null;
  const rules = group.children.filter((c): c is QbRule => c.type === 'rule');
  if (rules.length !== group.children.length) return null;
  const first = rules[0];
  const same = rules.every((r) => r.field === first.field && r.op === first.op && !r.negated && r.values.length === 1);
  if (!same || !allowsMany(findField(schema, first.field), first.op)) return null;
  return { ...first, id: newId(), values: rules.map((r) => r.values[0]) };
}

/** Listings' channel:/status: tokens sit side by side at the top level; several of one read as one rule. */
function mergeTopLevelTokens(root: QbGroup, schema: SearchSchemaDto | undefined) {
  if (root.combinator !== 'and') return;
  const merged: QbNode[] = [];
  for (const child of root.children) {
    const field = child.type === 'rule' ? findField(schema, child.field) : undefined;
    const twin =
      child.type === 'rule' && field?.topLevelOnly
        ? merged.find(
            (m): m is QbRule => m.type === 'rule' && m.field === child.field && m.negated === child.negated,
          )
        : undefined;
    if (twin && child.type === 'rule') twin.values = [...twin.values, ...child.values];
    else merged.push(child);
  }
  root.children = merged;
}

/** A plain word the parser would read as a name search on its own. */
const BARE_WORD = /^[^\s()"':=<>!-][^\s()"':=<>!]*$/;

/** A value as search text: quoted when it has spaces or brackets, or could be misread. */
export function quoteValue(value: string): string {
  const v = value.replace(/"/g, '');
  return /[\s()]/.test(v) || v === '' || v.startsWith('-') || /^or$/i.test(v) ? `"${v}"` : v;
}

const filled = (r: QbRule) => r.values.map((v) => v.trim()).filter((v) => v.length > 0);

function ruleToken(rule: QbRule, value: string): string {
  if (rule.field === 'name' && rule.op === ':' && BARE_WORD.test(value) && !/^or$/i.test(value)) return value;
  return `${rule.field}${rule.op}${quoteValue(value)}`;
}

/** Builder rows as search text. Rules without a value are left out. */
export function serialize(root: QbGroup, schema?: SearchSchemaDto): string {
  return serializeGroup(root, true, schema);
}

function serializeNode(node: QbNode, schema: SearchSchemaDto | undefined): string {
  return node.type === 'group' ? serializeGroup(node, false, schema) : serializeRule(node, schema);
}

function serializeRule(rule: QbRule, schema: SearchSchemaDto | undefined): string {
  const values = filled(rule);
  if (values.length === 0) return '';
  const neg = rule.negated ? '-' : '';
  const field = findField(schema, rule.field);
  const many = allowsMany(field, rule.op) ? values : values.slice(0, 1);
  // Top-level tokens can't be grouped: side by side they already mean "any of".
  if (field?.topLevelOnly) return many.map((v) => `${neg}${ruleToken(rule, v)}`).join(' ');
  if (many.length === 1) return `${neg}${ruleToken(rule, many[0])}`;
  return `${neg}(${many.map((v) => ruleToken(rule, v)).join(' or ')})`;
}

function serializeGroup(group: QbGroup, isRoot: boolean, schema: SearchSchemaDto | undefined): string {
  const parts = group.children.map((c) => serializeNode(c, schema)).filter((p) => p.length > 0);
  if (parts.length === 0) return '';
  const joined = parts.join(group.combinator === 'or' ? ' or ' : ' ');
  if (isRoot && !group.negated) return joined;
  if (parts.length === 1 && !group.negated) return joined;
  return `${group.negated ? '-' : ''}(${joined})`;
}

// ---------------------------------------------------------------- checks

export type IssueLevel = 'error' | 'warning';

export interface QbIssue {
  id: string;
  level: IssueLevel;
  message: string;
}

const DAY = /^\d{4}-\d{1,2}-\d{1,2}$/;
const MONTH = /^\d{4}-\d{1,2}$/;
const YEAR = /^\d{4}$/;

export const isDateValue = (v: string) => DAY.test(v) || MONTH.test(v) || YEAR.test(v);
const isNumber = (v: string) => /^-?\d+(\.\d+)?$/.test(v);
const isMoney = (v: string) => /^\$?\d+(\.\d+)?$/.test(v);

/** Problems with the rows: unknown fields, operators a field doesn't take, missing or unreadable values. */
export function validate(root: QbGroup, schema: SearchSchemaDto | undefined, t: TFunction): QbIssue[] {
  const issues: QbIssue[] = [];
  const walk = (node: QbNode, depth: number, parent: QbGroup) => {
    if (node.type === 'group') {
      if (node.children.length === 0 && depth > 0)
        issues.push({ id: node.id, level: 'warning', message: t('search.builder.issues.emptyGroup') });
      node.children.forEach((c) => walk(c, depth + 1, node));
      return;
    }
    checkRule(node, depth === 1 && parent.combinator === 'and', schema, t).forEach((i) => issues.push(i));
  };
  walk(root, 0, root);
  return issues;
}

function checkRule(rule: QbRule, topLevel: boolean, schema: SearchSchemaDto | undefined, t: TFunction): QbIssue[] {
  const out: QbIssue[] = [];
  const add = (level: IssueLevel, key: string, params: Record<string, unknown> = {}) =>
    out.push({ id: rule.id, level, message: t(`search.builder.issues.${key}`, { field: rule.field, ...params }) });
  const field = findField(schema, rule.field);
  if (!field && schema) {
    if (schema.strict) add('error', 'unknownFieldStrict');
    else add('warning', 'unknownField');
  }
  if (field && !field.ops.includes(rule.op)) add('error', 'badOperator', { op: rule.op });
  const values = filled(rule);
  if (values.length === 0) {
    add('error', 'needsValue');
    return out;
  }
  if (field?.topLevelOnly && !topLevel) add('error', 'topLevelOnly');
  if (!field) return out;
  for (const v of values) {
    // Ordering a number against a word is usually a typo (MTG's pow>tou is the exception, so only warn).
    if (field.valueKind === 'number' && !isNumber(v) && ['<', '>', '<=', '>='].includes(rule.op))
      add('warning', 'notNumber', { value: v });
    else if (field.valueKind === 'money' && !isMoney(v)) add('error', 'notMoney', { value: v });
    else if (field.valueKind === 'date' && !isDateValue(v)) add('error', 'notDate', { value: v });
    else if (
      (field.valueKind === 'flag' || field.valueKind === 'condition' || field.valueKind === 'boolean') &&
      field.choices.length > 0 &&
      !field.choices.some((c) => c.toLowerCase() === v.toLowerCase())
    )
      add(schema?.strict || field.valueKind === 'flag' ? 'error' : 'warning', 'unknownValue', { value: v });
  }
  return out;
}

// ---------------------------------------------------------------- plain English

/** A field's display name: a translated label for the shared fields, the token for a game's own. */
export function fieldLabel(t: TFunction, name: string): string {
  return t(`search.builder.fields.${name}`, { defaultValue: name.charAt(0).toUpperCase() + name.slice(1) });
}

/** An operator's words for a field kind ("contains", "is at least", "is before"…). */
export function opLabel(t: TFunction, op: string, kind: SearchValueKind | undefined): string {
  const list = kind ? isListKind(kind) : false;
  const date = kind === 'date';
  switch (op) {
    case ':':
      return t(
        date
          ? 'search.builder.ops.on'
          : list || kind === 'number' || kind === 'money' || kind === 'color'
            ? 'search.builder.ops.is'
            : 'search.builder.ops.contains',
      );
    case '=':
      return t(date ? 'search.builder.ops.on' : list ? 'search.builder.ops.is' : 'search.builder.ops.exactly');
    case '!=':
      return t('search.builder.ops.isNot');
    case '<':
      return t(date ? 'search.builder.ops.before' : 'search.builder.ops.lessThan');
    case '>':
      return t(date ? 'search.builder.ops.after' : 'search.builder.ops.moreThan');
    case '<=':
      return t(date ? 'search.builder.ops.onOrBefore' : 'search.builder.ops.atMost');
    case '>=':
      return t(date ? 'search.builder.ops.onOrAfter' : 'search.builder.ops.atLeast');
    default:
      return op;
  }
}

/** The rows as a sentence: "Name contains bolt AND (Set is any of DOM, M19 OR NOT Is foil)". */
export function summarize(root: QbGroup, schema: SearchSchemaDto | undefined, t: TFunction): string {
  const describe = (node: QbNode, isRoot: boolean): string => {
    if (node.type === 'rule') {
      const values = filled(node);
      if (values.length === 0) return '';
      const field = findField(schema, node.field);
      const many = allowsMany(field, node.op) && values.length > 1;
      const text = many
        ? t('search.builder.summary.anyOf', {
            field: fieldLabel(t, node.field),
            values: values.join(', '),
          })
        : `${fieldLabel(t, node.field)} ${opLabel(t, node.op, field?.valueKind)} ${values[0]}`;
      return node.negated ? t('search.builder.summary.not', { text }) : text;
    }
    const parts = node.children.map((c) => describe(c, false)).filter((p) => p.length > 0);
    if (parts.length === 0) return '';
    const joined = parts.join(
      ` ${node.combinator === 'or' ? t('search.builder.summary.or') : t('search.builder.summary.and')} `,
    );
    const wrapped = isRoot || parts.length === 1 ? joined : `(${joined})`;
    return node.negated ? t('search.builder.summary.not', { text: isRoot ? `(${joined})` : wrapped }) : wrapped;
  };
  return describe(root, true);
}

// ---------------------------------------------------------------- tree edits

/** Replace the node with this id (or drop it when `next` is null). Returns a new tree. */
export function updateNode(root: QbGroup, id: string, next: QbNode | null): QbGroup {
  const visit = (group: QbGroup): QbGroup => ({
    ...group,
    children: group.children.flatMap((c) => {
      if (c.id === id) return next ? [next] : [];
      return c.type === 'group' ? [visit(c)] : [c];
    }),
  });
  return root.id === id && next?.type === 'group' ? next : visit(root);
}

/** Move a child up (-1) or down (+1) within its group. */
export function moveNode(root: QbGroup, id: string, delta: -1 | 1): QbGroup {
  const visit = (group: QbGroup): QbGroup => {
    const at = group.children.findIndex((c) => c.id === id);
    if (at >= 0) {
      const to = at + delta;
      if (to < 0 || to >= group.children.length) return group;
      const children = [...group.children];
      [children[at], children[to]] = [children[to], children[at]];
      return { ...group, children };
    }
    return { ...group, children: group.children.map((c) => (c.type === 'group' ? visit(c) : c)) };
  };
  return visit(root);
}

/** A copy of a node with fresh ids, placed right after it. */
export function duplicateNode(root: QbGroup, id: string): QbGroup {
  const clone = (n: QbNode): QbNode =>
    n.type === 'group' ? { ...n, id: newId(), children: n.children.map(clone) } : { ...n, id: newId(), values: [...n.values] };
  const visit = (group: QbGroup): QbGroup => ({
    ...group,
    children: group.children.flatMap((c) => (c.id === id ? [c, clone(c)] : [c.type === 'group' ? visit(c) : c])),
  });
  return visit(root);
}

/** The node with this id, anywhere in the tree. */
export function findNode(root: QbGroup, id: string): QbNode | undefined {
  if (root.id === id) return root;
  for (const c of root.children) {
    if (c.id === id) return c;
    if (c.type === 'group') {
      const found = findNode(c, id);
      if (found) return found;
    }
  }
  return undefined;
}

/** The group holding this node (undefined for the root). */
export function parentOf(root: QbGroup, id: string): QbGroup | undefined {
  for (const c of root.children) {
    if (c.id === id) return root;
    if (c.type === 'group') {
      const found = parentOf(c, id);
      if (found) return found;
    }
  }
  return undefined;
}

/** Whether `id` is `ancestorId` or sits somewhere inside it. */
export function isWithin(root: QbGroup, id: string, ancestorId: string): boolean {
  const ancestor = findNode(root, ancestorId);
  return !!ancestor && (ancestor.id === id || (ancestor.type === 'group' && !!findNode(ancestor, id)));
}

export type DropPosition = 'before' | 'after' | 'inside';

/**
 * Move a node next to another (before / after it) or to the end of a group (inside). Moving a group into
 * itself or one of its own groups does nothing.
 */
export function moveNodeTo(root: QbGroup, id: string, targetId: string, pos: DropPosition): QbGroup {
  const node = findNode(root, id);
  if (!node || node.id === root.id || isWithin(root, targetId, id)) return root;
  return insertNode(updateNode(root, id, null), node, targetId, pos);
}

function insertNode(root: QbGroup, node: QbNode, targetId: string, pos: DropPosition): QbGroup {
  const visit = (group: QbGroup): QbGroup => {
    if (pos === 'inside' && group.id === targetId) return { ...group, children: [...group.children, node] };
    const at = group.children.findIndex((c) => c.id === targetId);
    if (at >= 0 && pos !== 'inside') {
      const children = [...group.children];
      children.splice(pos === 'before' ? at : at + 1, 0, node);
      return { ...group, children };
    }
    return { ...group, children: group.children.map((c) => (c.type === 'group' ? visit(c) : c)) };
  };
  return visit(root);
}

/**
 * Add a node where the user is working: into the focused group, or right after the focused condition;
 * with nothing focused, at the end of the whole search.
 */
export function addNear(root: QbGroup, focusedId: string | null, node: QbNode): QbGroup {
  const focused = focusedId ? findNode(root, focusedId) : undefined;
  if (!focused) return insertNode(root, node, root.id, 'inside');
  if (focused.type === 'group') return insertNode(root, node, focused.id, 'inside');
  return insertNode(root, node, focused.id, 'after');
}
