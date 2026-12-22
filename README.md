# WhatsApp Demo

A small app that sends WhatsApp **utility template** messages from C# and lets you read and answer the replies.

- `backend/`: ASP.NET Core (.NET 10), with a SQLite database file that is created on first run
- `frontend/`: Angular 22

## How it works

```
Angular  ──/api──►  ASP.NET Core  ──────►  WhatsApp Cloud API  ──►  customer
                         ▲                                              │
                         └────────────── /webhook  ◄── reply, status ───┘
```

1. You pick an approved utility template, fill in its values and send it.
2. WhatsApp calls `/webhook` with delivery updates and with the customer's replies.
3. For 24 hours after a customer writes, you can answer with free text. After that, WhatsApp only accepts a template, and the app switches to that by itself.

## What you need

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org) 22.22.3 or later, or 24.15 or later
- A Meta app with WhatsApp added, connected to your verified business
- At least one approved **utility** template (WhatsApp Manager > Message templates)
- A payment method on your WhatsApp Business account. Since 1 October 2026, Meta [charges for free-text replies](https://developers.facebook.com/documentation/business-messaging/whatsapp/pricing/non-template-messages/) as well as templates

## Set it up

### 1. Add your settings

Keep these out of the code. This repository is public, and anyone with the access token can send messages from your number. `dotnet user-secrets` stores them in your user profile, outside the repository.

```
cd backend/WhatsAppDemo.Api
dotnet user-secrets set "WhatsApp:PhoneNumberId" "..."
dotnet user-secrets set "WhatsApp:BusinessAccountId" "..."
dotnet user-secrets set "WhatsApp:AccessToken" "..."
dotnet user-secrets set "WhatsApp:AppSecret" "..."
dotnet user-secrets set "WhatsApp:WebhookVerifyToken" "..."
dotnet user-secrets set "App:AccessKey" "..."
```

To find the IDs, open your app at [developers.facebook.com/apps](https://developers.facebook.com/apps). Go to **Use cases** (the pencil icon), click **Customize** next to "Connect with customers through WhatsApp", then open **API Setup**. Older apps may show **WhatsApp > API Setup** in the left menu instead.

| Setting | Where it comes from |
| --- | --- |
| `PhoneNumberId` | API Setup, "Phone number ID". This is an ID, not the phone number itself |
| `BusinessAccountId` | API Setup, "Messaging account ID". It used to be called "WhatsApp Business Account ID" |
| `AccessToken` | Business settings > System users > Generate token, with `whatsapp_business_messaging` and `whatsapp_business_management`. The token on the API Setup page also works for a first try, but it expires quickly |
| `AppSecret` | Meta app > App settings > Basic |
| `WebhookVerifyToken` | Any random text you make up. You type it into Meta in step 3 |
| `App:AccessKey` | A password you make up, at least 16 characters. You type it to open the app |

### 2. Run it

In one terminal:

```
cd backend/WhatsAppDemo.Api
dotnet run
```

In another:

```
cd frontend
npm install
npm start
```

Open http://localhost:4200 and enter your access key. You can send templates now. Replies need step 3.

### 3. Connect the webhook

Meta needs a public HTTPS address to deliver replies. While developing, use a tunnel to port 5150, for example with [cloudflared](https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/downloads/):

```
cloudflared tunnel --url http://localhost:5150
```

In the Meta app, open **Configuration**, in the same menu as API Setup (Use cases > Customize):

1. Set the callback URL to `https://<your tunnel address>/webhook` and the verify token to your `WebhookVerifyToken`, then save.
2. Subscribe to the `messages` field.
3. If test calls arrive but real replies do not, switch the app to Live mode. Meta holds back some webhooks in development mode.

## Tests

```
cd backend && dotnet test
cd frontend && npm test
```

The tests use a stand-in for WhatsApp, so they send nothing and cost nothing.

## Limits

- Templates with an image, video or document header, or with a button that needs a value, are listed but cannot be sent.
- Incoming photos and files show as a label such as `[image]` and are not downloaded.
- There is one shared access key and no user accounts. Add proper sign-in before several people use it.
- The database is created by the app and has no migrations. If you change the entities, delete `whatsapp-demo.db` or [add migrations](https://learn.microsoft.com/ef/core/managing-schemas/migrations/).
