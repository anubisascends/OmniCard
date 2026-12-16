// The sidebar's rules (components/nav/navModel.ts): visibility by permission / role / edition, empty-group
// pruning, which item a page belongs to, and where a sectioned page's old `?tab=` links land.
// Run with `npm test` (Node's own test runner; Node strips the TypeScript types).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  activeItem,
  groupOf,
  isAllowed,
  sectionTarget,
  startsWithPath,
  visibleTree,
  type NavGate,
  type NavSection,
  type NavTree,
} from '../src/components/nav/navModel.ts';

const gate = (over: Partial<NavGate> & { perms?: string[] } = {}): NavGate => {
  const perms = new Set(over.perms ?? []);
  return {
    can: (p) => perms.has(p),
    isAdmin: over.isAdmin ?? false,
    isPersonal: over.isPersonal ?? false,
    pinSession: over.pinSession ?? false,
  };
};

const tree: NavTree = {
  pinned: [{ id: 'dashboard', to: '/', labelKey: 'd', icon: null, perm: ['dashboard.view'] }],
  groups: [
    {
      id: 'collection',
      labelKey: 'c',
      icon: null,
      items: [
        { id: 'collection', to: '/collection', labelKey: 'x', icon: null, perm: ['collection.view'], owns: ['/card/'] },
        { id: 'locations', to: '/locations', labelKey: 'x', icon: null, owns: ['/location/', '/binder/', '/audit/'] },
        { id: 'trades', to: '/trades', labelKey: 'x', icon: null, perm: ['trades.view'] },
      ],
    },
    {
      id: 'sales',
      labelKey: 's',
      icon: null,
      items: [
        { id: 'register', to: '/register', labelKey: 'x', icon: null, perm: ['sales.counter.sell'], requiresStoreEdition: true },
        { id: 'sales.orders', to: '/sales/orders', labelKey: 'x', icon: null, perm: ['sales.orders.view'] },
        { id: 'preorders.list', to: '/preorders/list', labelKey: 'x', icon: null, requiresStoreEdition: true },
      ],
    },
    {
      id: 'buying',
      labelKey: 'b',
      icon: null,
      items: [
        { id: 'intake', to: '/intake', labelKey: 'x', icon: null },
        { id: 'intake-history', to: '/intake/history', labelKey: 'x', icon: null },
      ],
    },
    {
      id: 'administration',
      labelKey: 'a',
      icon: null,
      items: [
        { id: 'settings.users', to: '/settings/users', labelKey: 'x', icon: null, requiresAdmin: true, requiresStoreEdition: true },
        { id: 'settings.backup', to: '/settings/backup', labelKey: 'x', icon: null, personalOnly: true },
      ],
    },
  ],
  footer: [{ id: 'help', to: '/help', labelKey: 'h', icon: null }],
};

const ids = (t: NavTree) => [...t.pinned, ...t.groups.flatMap((g) => g.items), ...t.footer].map((i) => i.id);

test('items need one of their permissions', () => {
  assert.equal(isAllowed({ perm: ['a', 'b'] }, gate({ perms: ['b'] })), true);
  assert.equal(isAllowed({ perm: ['a', 'b'] }, gate({ perms: ['c'] })), false);
  assert.equal(isAllowed({}, gate()), true);
});

test('admin-only and edition rules', () => {
  assert.equal(isAllowed({ requiresAdmin: true }, gate()), false);
  assert.equal(isAllowed({ requiresAdmin: true }, gate({ isAdmin: true })), true);
  assert.equal(isAllowed({ requiresStoreEdition: true }, gate({ isPersonal: true })), false);
  assert.equal(isAllowed({ personalOnly: true }, gate()), false);
  assert.equal(isAllowed({ personalOnly: true }, gate({ isPersonal: true })), true);
});

test('Personal hides store-only items but keeps orders and trades', () => {
  const personal = visibleTree(
    tree,
    gate({ isPersonal: true, isAdmin: true, perms: ['sales.orders.view', 'trades.view', 'sales.counter.sell'] }),
  );
  const seen = ids(personal);
  assert.ok(seen.includes('trades'));
  assert.ok(seen.includes('sales.orders'));
  assert.ok(!seen.includes('register'));
  assert.ok(!seen.includes('preorders.list'));
  assert.ok(!seen.includes('settings.users'));
  assert.ok(seen.includes('settings.backup'));
});

test('a group whose items are all hidden is dropped', () => {
  const visible = visibleTree(tree, gate({ isPersonal: true }));
  const groups = visible.groups.map((g) => g.id);
  assert.ok(!groups.includes('sales'), 'sales: register + pre-orders are store-only, orders needs a permission');
  assert.ok(groups.includes('administration'), 'backup is Personal-only');
  assert.deepEqual(visible.pinned, [], 'no dashboard.view');
});

test('a PIN session sees only the counter pages and Help', () => {
  const pin = visibleTree(tree, gate({ pinSession: true, perms: ['sales.counter.sell', 'collection.view'] }));
  assert.deepEqual(ids(pin), ['register', 'preorders.list', 'help']);
});

test('startsWithPath respects segment boundaries', () => {
  assert.equal(startsWithPath('/sales/orders', '/sales'), true);
  assert.equal(startsWithPath('/sales', '/sales'), true);
  assert.equal(startsWithPath('/salesman', '/sales'), false);
  assert.equal(startsWithPath('/collection', '/'), false);
  assert.equal(startsWithPath('/', '/'), true);
});

test('detail pages light the item that owns them', () => {
  assert.equal(activeItem(tree, '/binder/12')?.id, 'locations');
  assert.equal(activeItem(tree, '/location/3')?.id, 'locations');
  assert.equal(activeItem(tree, '/audit/3')?.id, 'locations');
  assert.equal(activeItem(tree, '/card/99')?.id, 'collection');
  assert.equal(groupOf(tree, activeItem(tree, '/binder/12')?.id)?.id, 'collection');
});

test('the most specific item wins', () => {
  assert.equal(activeItem(tree, '/intake/history')?.id, 'intake-history');
  assert.equal(activeItem(tree, '/intake')?.id, 'intake');
  assert.equal(activeItem(tree, '/')?.id, 'dashboard');
  assert.equal(activeItem(tree, '/account'), null);
});

const sections: NavSection[] = [
  { key: 'orders', labelKey: 'o' },
  { key: 'low-stock', labelKey: 'l' },
  { key: 'suppliers', labelKey: 's' },
];

test('a section the user sees needs no redirect', () => {
  assert.deepEqual(sectionTarget(sections, 'suppliers', null), { section: sections[2], redirect: false });
});

test('the bare page goes to the first section', () => {
  assert.deepEqual(sectionTarget(sections, undefined, null), { section: sections[0], redirect: true });
});

test('an old ?tab= link goes to its section, renamed if need be', () => {
  assert.equal(sectionTarget(sections, undefined, 'suppliers').section?.key, 'suppliers');
  assert.equal(sectionTarget(sections, undefined, 'lowStock', { lowStock: 'low-stock' }).section?.key, 'low-stock');
  assert.equal(sectionTarget(sections, undefined, 'nonsense').section?.key, 'orders');
});

test('an unknown or hidden section falls back to the first visible one', () => {
  const visible = sections.slice(1);
  assert.deepEqual(sectionTarget(visible, 'orders', null), { section: sections[1], redirect: true });
  assert.deepEqual(sectionTarget(visible, 'bogus', null), { section: sections[1], redirect: true });
});

test('nothing visible means nowhere to go', () => {
  assert.deepEqual(sectionTarget([], undefined, 'orders'), { section: null, redirect: false });
});
