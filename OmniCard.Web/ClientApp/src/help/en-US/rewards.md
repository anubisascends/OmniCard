# Reward program

Give regular customers points for what they buy. They climb levels that earn points faster, and pay with their points at the [Counter](help:counter) and the [Register](help:register). You decide what each department earns, what points are worth and what each level takes.

> [!NOTE]
> The reward program is part of OmniCard Server and is off until an administrator turns it on in **Administration** ▸ **Reward Program**.

## How it works

- A sale to a named customer earns points once it's paid for. **Walk-in** sales earn nothing, so pick the customer before you take payment.
- Points come from what the customer spends in each [department](help:administration#departments), after discounts and points used, and before tax. Each department's total on the sale is rounded down to whole points.
- The customer's level multiplies the points, and can add a bonus to every sale.
- Points can pay for all or part of a later sale, but never its tax.

Counter sales and [pre-order](help:preorders) pickups earn when they're paid. A **Manual** [order](help:sales#work-with-orders) earns when it's first shipped or completed. TCGplayer and eBay orders don't earn points, and neither does buying a gift card.

## Set up the program

Administrators set it up in **Administration** ▸ **Reward Program**.

![The Reward Program section: the switch, what points are worth, the departments and the levels](rewards-settings.png)

1. Turn on **Run a reward program**.
2. Under **Using points**, set **Points for $1 of credit** (with 100, 500 points pay $5.00) and, if you like, **Fewest points at a time**. Turn off **Customers can pay with points** to let customers collect points without spending them yet. **Points can go below zero** decides what happens when [a refund takes back points already spent](help:rewards#returns-and-voids).
3. Under **Earning points**, set **Dollars per point**: with 1, every dollar earns a point; with 2, every two dollars do. A department can have its own rate in the table. Turn **Active** off for a department that earns nothing. **$100 earns** shows the result.
4. Click **Save**.

Changes count from the next sale. Points customers already have stay as they are, but what they're worth follows **Points for $1 of credit**.

### Levels

Click **Add level** for each level, from the lowest to the highest. For example, Bronze, Silver and Gold.

| Setting | What it does |
|---|---|
| **Name** and **Badge color** | What the level is called and the badge shown next to customers |
| **Qualifies by** | What a customer needs: points earned or money spent, in all or in the last days |
| **At least** and **Days** | How much, and how many days back it counts |
| **Points multiplier** | 1.25 gives a quarter more points on every sale |
| **Points for reaching it** | A bonus the customer gets once, on reaching the level |
| **Points for each sale** | A bonus on every sale that earns at least one point |

The arrows set the order. After each sale a customer moves up to the highest level they qualify for. A sale that passes several levels gives the bonus of each one. Bonus points don't count toward reaching a level. Sales never move a customer down.

Deleting a level moves its customers to the highest other level they qualify for, without a bonus.

## Pay with points

Pick the customer on the [Counter](/counter) or the [Register](/register). Their level, points and what those are worth appear under the customer, with about how many points the sale will earn.

![A sale on the Register with points used: the customer's points, the money they take off and the balance due](rewards-redeem.png)

1. Click **Redeem points**.
2. Choose **Points** or **Dollars** and type how much, or click **Use max**, **50%** or **Clear**. A sale never uses more than the customer has, or more than it costs before tax: **points can't pay tax**.
3. Click **Redeem**. The totals show what the points pay and the **Balance due**.
4. Click **Pay** and take the rest by cash, card or any other way. When points pay for everything and there's no tax, just click **Complete sale**.

Click **Change** to use a different number of points, or **Clear** to use none. The points only leave the customer's balance when the sale is paid, or at once when you take them as a [partial payment](help:register#take-a-partial-payment). If the customer used them somewhere else in the meantime, the sale is refused and reloaded so you can check it.

The banner after the sale, and the receipt, show the points earned and the customer's new balance. A new level shows on the banner too.

When a customer picks up a pre-order, or pays for a **Manual** order, points are one of the ways to pay: **Reward points**. They can't pay the tax there either. A pre-order's deposit can't be paid with points.

## A customer's points

[Sales ▸ Customers](/sales/customers) shows each customer's **Level** and **Points**. Click the points or the badge button to open their rewards: the balance and what it's worth, how far the next level is, and every change to their points. Click a sale in the history to open its order.

![A customer's rewards: the balance, the way to the next level, and the history](rewards-customer.png)

With the **Sales · Customers ▸ Adjust store credit and reward points** permission you can also:

- **Adjust points**: add points, or take them off with a negative number. A reason is required. Points added by hand count toward levels.
- **Set the level**: put the customer on a level yourself. This gives no bonus. Tick **Lock this level** to keep sales from changing it.

Both are kept in the history or the [audit log](help:administration#audit-log).

## Returns and voids

- **Void** a sale and everything goes back: points that paid for it return to the customer, and points it earned are taken back.
- **Return** part of a sale and the points earned on it are worked out again for what's left. A level the sale reached is undone if the customer no longer qualifies.
- What was paid with points goes back as points, under **Refund to** ▸ **Reward points**. It can't be handed out as money. If the customer keeps some of the items, the money for the tax on those stays with the sale, so more of the refund goes back as points.

A customer may have already spent the points a return takes back. What happens then depends on **Points can go below zero** in the program's settings:

- **On** (the default): their balance goes below zero. They earn it back with their next purchases before they have points to use again.
- **Off**: only the points they still have are taken back. The rest shows as **Points let go** in their history. Customers who were already below zero when you turned it off stay there until they earn it back or you adjust their points.

## Related topics

- [Counter](help:counter) and [Register](help:register): ringing up sales
- [Sales](help:sales#manage-customers): customers and store credit
- [Administration](help:administration#departments): departments
