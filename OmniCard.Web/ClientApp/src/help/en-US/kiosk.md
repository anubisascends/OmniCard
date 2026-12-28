# Customer kiosk

Put a tablet or computer in your store where customers browse the cards you choose, tap the ones they want, and send a pick list to the counter. Staff pull the cards and turn the list into an order.

## How the kiosk works

1. An administrator chooses which locations customers can browse, in **Administration ▸ Kiosk**.
2. An administrator sets up each kiosk device once by opening `/kiosk` on it.
3. A customer types their name on the kiosk and browses or searches the cards.
4. Each card the customer adds is **held** for them. No other kiosk, and no order, can take those copies while the hold lasts.
5. The customer taps **Send to counter**. The list appears in [Sales ▸ Kiosk queue](/sales/kiosk).
6. Staff pull the cards and click **Create order**. The sale then continues like any other order. See [Sales](help:sales).

> [!NOTE]
> Names are unique while a list is open. If a customer picks a name someone else is using, the kiosk asks them to add an initial or a nickname.

## Choose what customers can browse

Open [Administration ▸ Kiosk](/settings/kiosk). Only administrators can see it.

![The Kiosk settings](kiosk-settings.png)

- **Kiosk open**: when off, every kiosk shows a "closed" screen.
- **Browsable locations**: click **Add location** to choose a location. Customers can browse and hold every card in these locations. Click a location's **x** to remove it.
- **Idle timeout (minutes)**: when a customer stops using the kiosk for this long, their unsent list is cleared and the cards are released. Lists already sent to the counter never expire.
- **Show prices to customers**: shows each card's market price, and the list total, on the kiosk.
- **Show graded cards (slabs)**: adds a **Graded cards** list of the slabs in the browsable locations, on the kiosk and the public browsing page. While it's off, slabs aren't shown. See [Show slabs to customers](help:slabs#show-slabs-to-customers).
- **Show the Buy List to customers**: adds a **Cards we're looking for** button. See [What customers see](#what-customers-see).
- **Customer accounts**: lets customers sign in to their own account. See [Customer accounts](#customer-accounts).
- **Welcome message**: optional text shown on the kiosk's welcome screen.
- **Public browsing page**: lets people browse the same cards from home. See [Let customers browse from home](#let-customers-browse-from-home).

Click **Save** when you're done.

The kiosk never offers these copies, even when they're in a browsable location:

- copies listed on TCGplayer or eBay
- copies already on an open order
- copies another customer is holding
- cards marked missing or traded away
- graded cards, unless **Show graded cards (slabs)** is on

## Set up a kiosk device

1. On the device, open your OmniCard address followed by `/kiosk`, for example `http://omnicard.local/kiosk`.
2. Enter a **Kiosk name**, such as "Front counter". Staff see this name next to each list.
3. Enter an administrator's username and password, then click **Make this a kiosk**.

![Setting up a kiosk device](kiosk-enroll.png)

The device now only runs the kiosk. It isn't signed in to OmniCard: opening the rest of the app on it shows the normal sign-in screen. The administrator's password isn't stored on the device.

> [!TIP]
> Most tablets have a kiosk or "guided access" mode that locks the screen to one page. Use it to keep customers on the kiosk.

### Kiosks at more than one site

If you have more than one site, each kiosk stands in one site. A new kiosk starts in the **Default** site. To change it, open [Administration ▸ Kiosk](/settings/kiosk) and pick the kiosk's **Site** under **Kiosk devices**.

- Customers browse only the browsable locations in the kiosk's own site.
- Their pick lists become orders at the kiosk's site.
- The **Cards we're looking for** list shows the global Buy List plus the kiosk's site's list.

Turn on **Customers can search other sites** to let a kiosk's customers include the other sites' browsable locations too. They then see an **Include other stores** switch. Cards kept at another site are marked **At** and the site's name, and a held copy always stays at its own site. Changing a kiosk's site, or turning the switch off, clears the list of a customer who is still browsing on it.

### Take a device out of kiosk mode

- **On the device:** tap the **Card Kiosk** logo in the top-left corner five times quickly, then enter an administrator's username and password and click **Exit kiosk mode**.
- **From Administration:** in **Administration ▸ Kiosk**, under **Kiosk devices**, click **Revoke** next to the device. It stops working right away, and any unsent list on it is cleared. A revoked device can then be removed with **Delete**.

## What customers see

Customers type their name and tap **Start browsing**. They can:

- switch between games, if the browsable locations hold more than one
- switch between **Raw cards** and **Graded cards**, if graded cards are shown
- search by card name, set code or set name
- filter by **Set**, **Condition** and **Rarity** and, when prices are shown, by **Min price** and **Max price**
- sort by **Name** or, when prices are shown, by price
- tap a card to see a large image and its details
- tap **Add** to put a copy on their list

![Browsing cards on the kiosk](kiosk-browse.webp)

Each card shows how many copies are still available. Copies of the same printing in the same condition and language are shown together.

**My list** opens the pick list. Customers can change quantities, remove cards, and tap **Send to counter**. The kiosk then thanks them and returns to the welcome screen for the next customer.

![A customer's pick list](kiosk-pick-list.webp)

**Cards we're looking for** opens the [Buy List](help:buy-list), so customers know what to bring in. It's on the welcome screen and at the top while browsing. It shows each wanted card's art and name, plus any wanted printing or finish, and marks the keenest ones **Really want** or **Most wanted**. Customers never see quantities, prices or staff notes. The button doesn't show when nothing is wanted.

![The Cards we're looking for screen on the kiosk](kiosk-buy-list.png)

**Start over** clears the list and releases the cards. If nobody touches the kiosk for most of the idle timeout, it asks "Are you still there?" and clears the list a minute later.

## Customer accounts

A customer can sign in at the kiosk to see their rewards and address and to keep their own buy list. They can still browse and send a pick list without signing in.

### New customers create their own account

A new customer taps **New here? Create an account** on the welcome screen or under **Sign in**. They enter:

- their name
- an email address, a phone number or both: they sign in with either one
- a PIN of 4 to 6 digits, twice

![Creating an account on the kiosk](kiosk-sign-up.png)

They're signed in right away and appear in [Sales ▸ Customers](/sales/customers), with the note "Signed up at the customer kiosk." You don't have to do anything.

> [!NOTE]
> An email address or phone number that is already on file can't be used, even if that customer has no PIN yet. Otherwise anyone who knows a customer's email could open their account. Those customers [set a PIN with an emailed code](#customers-already-on-file-set-their-own-pin), or get one from you. A family that shares a phone number can each sign up with their own email address and leave the phone number out.

A form nobody finishes closes after 90 seconds. One kiosk takes up to 20 new accounts an hour.

### Customers already on file set their own PIN

Someone you already have in **Sales ▸ Customers** can set their first PIN, or replace one they forgot, without staff. This needs a [mail server](#set-up-email) and an email address in their record.

1. They tap **Sign in**, then **No PIN yet, or forgot it?**
2. They enter their email address and tap **Send code**.
3. They type the 6-digit code from the email and a new PIN, twice.

![Setting a PIN with a code from an email](kiosk-pin-code.png)

They're signed in right away. The code works for 10 minutes, on that kiosk only, and stops working after 5 wrong tries. An address can get 5 codes an hour. If several customers share the address, the email has a code for each of them by name.

The kiosk always says "If that address is on file, a code is on its way", so nobody can use it to find out who your customers are. A customer whose record has only a phone number, or an old email address, gets their PIN from you.

#### Set up email

Open [Administration ▸ Kiosk](/settings/kiosk) and find the **Email** card. You need the details of a mailbox the store sends from. Your email provider lists them under "SMTP".

![The Email settings](kiosk-email.png)

1. Enter the **Mail server (SMTP)**, the **Port** (usually 587), the **Mail user name** and the **Mail password**.
2. Enter the address to **Send from**, and your **Store name**, which customers see as the sender.
3. Click **Save email settings**.
4. Enter your own address under **Send a test to** and click **Send test**.

> [!TIP]
> Gmail and Outlook usually want an app password, which you create in your account's security settings, not your normal one.

The password is stored encrypted and never shown again. If a customer says no code arrives, send yourself a test first.

### Give a customer a PIN

1. Open [Sales ▸ Customers](/sales/customers). The customer needs an email address or a phone number: they sign in with it.
2. Click the PIN icon in their row. It's colored when they have a PIN already.
3. Type a **New PIN** of 4 to 6 digits, or leave it empty to have one made up. Then click **Set PIN** or **Reset PIN**.
4. Tell the customer the PIN. It isn't shown again, but you can always set a new one.

**Remove PIN** takes the customer's PIN away. With [email](#set-up-email) set up, they can still set a new one by code; to stop that, remove their email address too. A new PIN also unlocks an account and signs it out everywhere.

> [!NOTE]
> After 5 wrong PINs in a row, that customer can't sign in for 15 minutes. After 10 failed sign-ins on one kiosk, nobody can sign in there for a few minutes. A failed sign-in never says whether the email address or phone number is on file. Creating an account does, so those tries count toward the 10.

### What a signed-in customer can do

They tap **Sign in** at the top of the kiosk, then **My account**:

- **Account** shows their reward level, points, how far the next level is, their store credit, and their address. They can change the address and their PIN. **Show history** lists the last 20 changes to their store credit: the date, what it was for, the amount and the balance after it. They can only look: credit is added and spent at the counter.
- **My buy list** shows the cards they want and what became of each. **Looking for it** means none has come in. **One came in: we're checking it** means a copy is waiting for staff to confirm. **On hold for you!** means it's at the counter.

![A customer's account on the kiosk](kiosk-account.png)

To ask for a card, they search every card under **Add a card**, in stock or not. They can also tap **Add to my buy list** on a card while browsing. They choose the printing, how many (up to 20), the finish, the lowest condition, a highest price and a note.

These requests are the same as the ones staff add in [Customer buy lists](help:customer-holds). There they're marked **Added at kiosk** and show the customer's note. Customers never see your own notes, a request's priority, or the reasons staff enter for store credit.

### Events at the kiosk

**Events** on the kiosk lists the site's upcoming [events](help:events): the date, the game, the entry fee and how many spots are left. Anyone can look. To sign up, customers sign in to their account and tap **Sign up**, or **Join Waitlist** when the event is full.

For an event with a fee they choose how to pay:

- **Reserve, pay at the counter** keeps the spot for a while. They see by when to pay. This is what's picked unless they change it.
- **Pay now with store credit** shows only when their credit covers the whole fee.

They can give up an unpaid spot themselves. After paying, they ask at the counter.

![Upcoming events on the kiosk](events-kiosk.png)

### Signing out

Customers tap **Sign out**. If they walk away, the kiosk asks "Still there?" and signs them out 15 seconds later. **Start over** and sending a pick list sign them out too. Being signed out doesn't clear the pick list.

### Settings

In [Administration ▸ Kiosk](/settings/kiosk), under **Customer accounts**:

- **Enable customer account access**: when off, the kiosk has no **Sign in** button.
- **New customers can create their own account**: when off, only staff can set up an account.
- **Customers can change their address**: when off, they ask at the counter.
- **Sign out after (seconds)**: how long a signed-in customer can leave the kiosk untouched.
- **Open buy list cards per customer**: the kiosk takes no more cards from a customer with this many open requests. Staff can still add more.

## Let customers browse from home

The public browsing page shows the kiosk's cards to anyone with the link, without signing in. Link to it from your website or social media, or print it as a QR code.

1. Open [Administration ▸ Kiosk](/settings/kiosk).
2. Turn on **Enable public browsing**. It's off until you do.
3. Optionally enter a **Public page title**, such as your store's name, and a **Public page message**, such as your opening hours.
4. Click **Save**. The page's address appears under the switch: your OmniCard address followed by `/browse`.

![The public browsing page](kiosk-public-browse.webp)

Visitors search, filter and sort as on the kiosk, and click a card to see its details. They can only look:

- When there are upcoming [events](help:events), an **Events** tab lists them. Customers sign up in the store, and nobody's name is shown.
- There is no pick list, and cards can't be held or ordered from the page.
- It shows the same **Browsable locations** as the kiosk, and leaves out the same copies. Every site's browsable locations are included; with more than one site, each card says which one it's at.
- Prices follow **Show prices to customers**.
- Visitors never see what a card cost, the name of the location it's stored in, or anything about your customers.

A sold card disappears from the page within about half a minute. The page works on its own: it stays up while **Kiosk open** is off. Turn off **Enable public browsing** to take it down; visitors then see "Public catalog is currently unavailable".

> [!WARNING]
> People outside your store can only open the page if your OmniCard server can be reached from the internet. Ask whoever runs your server to set that up safely.

## Fulfill a pick list

Open [Sales ▸ Kiosk queue](/sales/kiosk). The **Kiosk queue** item in the sidebar shows how many lists are waiting, and so does the **Sales** group's icon while the group is closed.

![Kiosk pick lists on the Sales page](kiosk-queue.png)

Lists sent to the counter come first, oldest first. Each card shows **Where** it is stored: the location, plus the page and slot for binders. Customers who are still browsing are shown below, greyed out.

With more than one site, each list shows its kiosk's site. A card kept at another site starts with **At** and that site's name in bold, so you know to fetch it from there. The queue follows the site selector: a list shows up when its kiosk is in the chosen site or it holds a card kept there. You can only work on lists from kiosks in sites you can change.

1. Click **Start picking** so other staff know you have it. **Put back in queue** undoes this.
2. Pull the cards. If a card can't be found, or the customer changes their mind, click the bin icon to remove it, or the minus icon to remove one copy.
3. Click **Create order**. Keep **New customer** to create a customer with the name shown, or choose **Existing customer** and pick one.
4. The order is created with each card at the price the customer saw, and opens so you can finish the sale. See [Sales](help:sales).

To abandon a list, click **Cancel list**. Its cards become available again.

> [!WARNING]
> If a held card was sold or removed some other way, **Create order** stops and names the card. Remove it from the list, then try again.

## Permissions

Two permissions under **Sales · Kiosk** control the queue. See [Administration](help:administration).

- **View pick-list queue** shows **Sales ▸ Kiosk queue**.
- **Fulfill pick lists** allows claiming, editing and cancelling lists and creating orders from them.

Kiosk settings and devices are for administrators only.
