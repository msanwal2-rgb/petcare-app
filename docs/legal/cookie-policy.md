> **DRAFT — PENDING LEGAL REVIEW.** Written by the development team from the code (checked
> 2026-12-05: every cookie the API sets, every browser-storage key the web app uses, and every
> third-party script). Whether each item is exempt from consent is a legal question; the answers
> below are proposals.

# Cookie policy

**Version:** set when published · **Applies from:** set when published

Cookies are small files a website stores in your browser. "Local storage" is a similar store the site
itself reads. This page lists every one Leash uses.

**Leash uses no analytics, advertising or tracking cookies, and no third-party scripts except Stripe's
payment form when you pay by card.** Because everything below is strictly necessary for a service you
asked for, Leash does not show a cookie banner. If that ever changes, Leash will ask for your consent
before setting anything that is not necessary, and you will be able to withdraw it as easily.

## Cookies Leash sets

**`leash.session`** — keeps you signed in.
Set when you sign in; lasts 30 days, or until you sign out. HttpOnly (your browser's scripts cannot read
it) and limited to Leash's own site. *Strictly necessary* — the service you asked for (your account)
cannot work without it. No consent needed (proposed).

**`leash.oauth`** — carries a Google sign-in back to Leash.
Set only when you choose "Continue with Google"; lasts 10 minutes and is removed as soon as the sign-in
finishes. *Strictly necessary* for that sign-in. No consent needed (proposed).

**`.AspNetCore.Correlation.*`** — protects the Google sign-in against forgery.
Set only during a Google sign-in, for the minutes it takes. *Strictly necessary* (security of the
sign-in you asked for). No consent needed (proposed).

## Browser storage Leash uses

**`leash-cart`** (local storage) — the products and quantities in your store cart, so a half-filled cart
survives closing the tab. It stays on your device until you check out or clear it; Leash's servers never
read it. *Strictly necessary* for the cart you are filling. No consent needed (proposed).

## Third parties

**Stripe** (payments). When you pay by card, the payment form loads from `js.stripe.com`. Stripe uses
its own cookies (such as `__stripe_mid` and `__stripe_sid`) and device signals to prevent fraud. They are
set only on the card step and never when payments run in demo mode. [LAWYER: whether fraud-prevention
cookies of a payment provider are strictly necessary for the payment the person asked for; the exact
cookie names and lifetimes are Stripe's and must be checked against the live integration.]

**Google** sets its own cookies on Google's pages if you choose to sign in with Google. Those are
governed by Google's policies.

## Your choices

You can delete cookies and local storage in your browser settings at any time. If you delete
`leash.session` you are signed out; if you delete `leash-cart` your cart is emptied.

## Changes

A new version of this page is published whenever the cookies change. Every version stays available.
