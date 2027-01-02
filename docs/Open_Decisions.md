# Nabda: Open Decisions

**Last updated:** 28 December 2026

Questions the product owner will answer later. Until then, development uses the choice under "For now". When one is decided, move it to the table at the end with the date.

## 1. WhatsApp and SMS providers

| | |
|---|---|
| **Question** | Do we connect to WhatsApp directly through Meta or through a provider? Which SMS company in Egypt is the backup? |
| **Decided** | WhatsApp first, SMS as the backup |
| **Still open** | Meta directly or a reseller? Which SMS company and sender name? Who starts Meta's business verification, and with which phone number? |
| **Also** | Is paying for both messages acceptable when WhatsApp takes over 5 seconds? For now: yes |
| **For now** | A fake sender for development. No real message is sent |
| **Needed before** | The first test with real phones. Ask early: the WhatsApp account, its message templates and the SMS sender name all need approval |
| **To compare** | Monthly fees as well as the price per message, delivery to all four networks, Arabic text, sender name registration, delivery reports. Long Arabic texts count as several SMS |
| **Cost of changing later** | Small. One new class and its settings |

## 2. Login of doctors and receptionists (clinic login)

| | |
|---|---|
| **Question** | Do they log in by phone only, or by email too? |
| **For now** | Phone only. One person can work in several clinics, and chooses the clinic after the password is checked |
| **Why it is open** | The architecture document also allows email, but these accounts hold a generated placeholder email |
| **Needed before** | The new login screens are released (task T-04) |
| **Cost of changing later** | Medium. Email login needs a real, verified email for each account |

## 3. Login of platform staff

| | |
|---|---|
| **Question** | Do they log in by username or email, and do they need a second step such as a code? |
| **For now** | Username or email, with a password only |
| **Needed before** | Launch, because these accounts can see every doctor's application and payment |
| **Cost of changing later** | Medium |

## 4. How long a login lasts

| Who | For now |
|---|---|
| Doctors, receptionists and platform staff | 12 hours |
| The same, with "remember me" | 7 days without use, 30 days at most |
| Patients | 30 days without use, 90 days at most |

**Needed before:** launch. **Cost of changing later:** none. These are settings (`App.Login.*`), not code.

## 5. Forgotten passwords

| | |
|---|---|
| **Question** | How does someone set a new password? |
| **For now** | A code sent to their phone. This is not in the development plan yet and needs its own task, after the OTP service (P-04) |
| **Needed before** | Doctor registration opens (phase 4) |
| **Depends on** | The SMS provider |

## 6. Patient file retention

| | |
|---|---|
| **Question** | How long are patient files kept after a doctor leaves? This is decision D9 |
| **For now** | Nothing is deleted automatically |
| **Needed before** | Any real patient data is stored |
| **Who answers** | The legal adviser |

## 7. GitHub repository

| | |
|---|---|
| **Question** | Should the repository stay public? Everyone can read the code and the business plan, and the MIT licence lets them use the code. If it becomes private, do we pay for a GitHub plan that can block merging when a check fails? |
| **For now** | Public, on the free plan. Changes are merged only when all checks pass. Blocking other merges can be turned on for free while it is public (see the README) |
| **Needed before** | A second developer joins |

## 8. Doctor registration

These come from the plan for phase 4. Each needs an answer before doctors can register.

| Question | For now |
|---|---|
| Does every practice licence have an expiry date? | A date is required for the licence and the syndicate card |
| May two doctors share one phone number? | No |
| How does a doctor who lost their number get back in? | No process yet. Platform staff handle it by hand |
| Must staff check a doctor's photo before it appears? | No |
| How long are documents of unfinished applications kept? | Nothing is deleted |
| Who writes the data processing agreement? Must doctors accept it again when it changes? | A placeholder text. Doctors accept again only at their next publish request |

## 9. Limits on message cost

| | |
|---|---|
| **Question** | What is the most we may spend on messages in a day? May we show an "I am not a robot" check, and from which service? One is recommended before public booking opens |
| **For now** | At most 300 verification messages an hour and 2,000 a day on the whole platform, and 10 a day for each phone, with a warning at half of the hourly limit. Outside development, doctor registration and the password reset of the portal send no code until a robot check service is set up. The public pages have no robot check, so their codes may use at most 70% of these limits and the rest is kept for the other two. **To decide:** attackers with about 11 addresses can still use up the public share for an hour, and then no patient can book online. A robot check on the public pages would stop them, but needs JavaScript and an outside service. The daily limit of a phone and the platform limits also count SMS backups; the hourly limit of a phone counts codes |
| **Needed before** | Launch |

## 10. Monthly message allowance

| | |
|---|---|
| **Question** | How many messages does each plan include, and what happens when a clinic uses them all? |
| **For now** | 1,000 a month unless the plan says otherwise. The monthly report shows how many are used, and the portal warns at 80%. After the limit, reminders stop. Codes and confirmations are still sent, so booking keeps working |
| **Needed before** | Subscription prices are set |
| **Cost of changing later** | Small. The number is a feature value of the plan |

## 11. Subscription prices

| | |
|---|---|
| **Question** | What does each plan cost per month? Is the trial free, and for how long? |
| **For now** | Not set. Ask 5 to 10 doctors what they pay today |
| **Needed before** | The first trial doctor is activated |

## 12. Scheduling

These come from the plan for phases 5 to 7. The code uses the choice under "For now".

| Question | For now |
|---|---|
| Which places in a session are kept for the clinic itself? | The last ones. A long gap after an online booking may still reach into the next session's reserved place |
| Is travel time needed between two branches on the same day? | No |
| How early must a patient book, and how far ahead? | At least 60 minutes before, up to 30 days ahead |
| May reception add a patient to a full session? | No |
| May the same service cost more in one branch than in another? | No |
| May a patient book a date after the doctor's licence expires? | Yes, if the licence is valid on the day they book |
| A Thursday session runs until 02:00 and the doctor takes Friday off. Is the part after midnight cancelled? | No. Leave without times cancels the sessions that start on those days |
| Leave covers part of a session with a fixed number of patients. Does the number go down? | No. The doctor changes it |

## 13. Plans and payments

These come from the plan for phases 8 and 9.

| Question | For now |
|---|---|
| Does booking continue while a renewal receipt, sent before expiry, waits for review? | No |
| What does an upgrade in the middle of a month cost? | The full price difference, with the same end date |
| May a doctor who was finally rejected apply again? | No. The decision closes the account for good, and the same phone number cannot register again. The licence number is free, so that a wrong registration does not keep its real holder out. **To decide:** whether platform staff should be able to undo it |
| What does a final rejection give back? | The whole payment, always. Staff transfer it outside the system and then record it once, with the transfer's reference unless it was cash. Until then the clinic list and the home page show that it is owed. A month given for free owes nothing |
| What does a rejected doctor see? | They get a message, can still sign in, and read the reason on the subscription page |
| May a doctor leave with a refund before approval? | Platform staff decide |
| Must different people confirm payments and approve doctors? | No, but both names are recorded |
| May staff accept less than the price, or give free time for the trial? | Yes, with a written reason that is kept with the payment |
| What happens to branches above the limit of the chosen plan? | The oldest published ones stay active. The others are paused, not deleted |
| Can a clinic change its plan when it renews? | Yes. A higher plan starts when the payment is confirmed. Besides its own months, the clinic pays the price difference for each month left, a started one as a whole, except in the last 7 days. A plan that costs or allows less can be paid for in the last 7 days or after the end |
| What happens to receptionists above the limit of a lower plan? | The oldest accounts stay active. The others are deactivated, not deleted, and the doctor activates them again after moving to a higher plan. Paused branches come back by themselves |
| How does a doctor pay Nabda? | They transfer the money, then upload the receipt with its reference number. Nothing opens until an employee confirms that the money arrived. **Needed from the owner:** the InstaPay address, wallet or bank account, in Arabic and English. Staff write it on the plans page, and receipts cannot be sent before that |
| How many receipts can wait? | One for each doctor. Meanwhile no payment can be recorded for them by hand, so that one transfer does not count twice |
| What if the employee finds another amount or number of months? | They correct it when confirming. What the doctor wrote is kept too |
| What may a suspended clinic do? | Sign in and read. No changes and no new bookings |
| Who sets a receptionist's first password? | The doctor. The receptionist can change it after signing in |
| What happens to a receptionist's phone number when it changes? | The doctor removes the account and creates a new one |

## 14. Public doctor page

| Question | For now |
|---|---|
| How often may a doctor change the page link? | Up to 10 different links. Old ones keep working and are never given to another doctor |
| Which page does the QR code open? | The Arabic one, which links to the English one |
| Which phone number is on the page? | The number of each branch. The doctor's own number is never shown |
| What does a visitor see when documents expired or booking is paused? | "Online booking is not available now", without the reason |
| Does the page say that a doctor is not subscribed? | Yes, with the sentence of the specification. It may put doctors off, so ask the trial doctors |
| How large may a photo be? | 1 MB after the portal has made it smaller. Location and other hidden data are removed |
| Can visitors report a page, and can staff hide one? | Yes, both. See section 18 |
| When does a doctor hear that the paid time ends? | 7 days before, 2 days before, and when it has ended |

## 15. Booking without an account

| Question | For now |
|---|---|
| How many bookings may one phone number have? | 2 upcoming in all clinics together, and 1 a day with the same doctor. Only online bookings count. All limits are settings |
| A parent wants to book two children on one day | The second one calls the clinic. If this happens often, raise the daily limit |
| How long is a time kept while the patient enters the code? | 10 minutes, and at most 2 times for each phone |
| What happens after 3 missed appointments in 90 days with a doctor? | The next bookings of that phone with that doctor wait for approval |
| What can a patient change without an account? | With the booking number and a code: cancel, or move the appointment once, until the clinic's deadline |
| Does a moved appointment need approval again? | No. It keeps its status and price |
| Does a message name the clinic's branch or the service? | No. Only the doctor, date, time and booking number, because the others can show the specialty |
| Which questions does the form ask? | Name and mobile number only. Age and gender come when a service needs them |
| Is there a check against robots? | Not on these pages, which work without JavaScript. The limits on codes for each phone and address protect them |
| What is the approved consent text? | **Needed before launch.** The text now is temporary and says so |

For deployment: set `DataProtection__KeysPath` to a folder that survives a restart and is shared by all servers. Otherwise patients lose a booking that they have not confirmed yet.

## 16. Reception and the daily queue

| Question | For now |
|---|---|
| How does the reception record consent? | The patient reads or hears the text at the clinic and agrees, and the receptionist ticks the box. It is saved as consent on paper, with the version of the text |
| May the clinic move an appointment more than once, or after the patient's deadline? | Yes. The patient gets a message each time |
| Who cancelled, if the patient calls the clinic? | The receptionist says that the patient asked for it. It then does not count as cancelled by the doctor |
| May someone in the queue cancel or move? | No. The reception marks them as left first |
| How does a missed appointment get its status? | Only when the clinic closes the session. Nothing closes by itself, because a clinic that does not use the queue would mark all its patients as missed |
| What happens to someone who came but left before the visit? | When the session closes, their appointment is cancelled by the patient. It does not count as missed |
| What happens to online requests that were never answered? | When the session closes, they are cancelled by the clinic, and the patient gets a message |
| Can a session close early? | Not while an appointment is still to come. Move or cancel those first |
| A night session runs past midnight. How long can the reception work on it? | Until 3 hours after its end |
| Which name does a clinic see? | The one written in its own first booking. Another spelling would tell that the patient has been in another clinic |
| What is heard when a patient is called? | A chime, then the queue number if the computer has a voice in the language of the page. Never the name, because the whole waiting room hears it. Every open queue page sounds, unless its sound is turned off: within 15 seconds, or about a minute if its tab is hidden |
| Who sees phone numbers? | Only staff with the permission to view patients. The names show to everyone who can see appointments or the queue |

## 17. Reminders and the monthly report

| Question | For now |
|---|---|
| When is a patient reminded? | Once, 24 hours before (a setting), between 9 in the morning and 9 in the evening. The day before if the appointment has no time |
| Who gets no reminder? | Someone who booked, moved or was confirmed less than a day before, because they have just had a message |
| Does the report count what patients paid? | Not yet. A clinic can record payments since phase 12, but does not have to. It shows the prices of the completed visits |

## 18. Search and page reports

| Question | For now |
|---|---|
| Which doctors does the search show? | Everyone who has a page, also without a subscription (spec 3.4). Those with the final approval come first, then by name. Nobody can pay for a higher place |
| Which places have a page of their own? | Each markaz, by specialty. A governorate or city often has the same name as its markaz, and two pages for one name would compete with each other |
| When do search engines get a list? | From 3 doctors (the setting `App.PublicPages.MinDoctorsToIndex`). Smaller lists still work for visitors. The full list of doctors is the way into the search, so it is shown from the first doctor |
| Who can report a page? | Any visitor, without a name or phone number, 20 times an hour from one address, because phones on one network can share it. A doctor has 50 open reports at most |
| Does the doctor hear about a report? | No. An employee reads it, and can hide the page or close the report |
| How long are closed reports kept? | One year |
| How do visitors reach Nabda? | **Needed from the owner:** a phone number, WhatsApp number or email for the contact page (`App:Contact`). Until then the page only tells patients to call the clinic |
| What is the approved privacy policy? | **Needed before launch.** The text now is temporary, says so, and is not given to search engines |

## 19. Deposits and refunds of patients

| Question | For now |
|---|---|
| Who decides about a deposit? | The doctor, for each service: at the clinic, a deposit, or the full price. It is only for patients who book online, and only while the clinic shows an account to send money to |
| How long does a patient have to pay? | 30 minutes after the code. The appointment is made only with the receipt, so nobody has a booking without one. After the receipt the time stays theirs until the clinic has looked |
| What if the money was sent and the receipt came too late? | The patient calls. The clinic books by hand and records the payment |
| Does accepting a payment confirm the appointment? | Yes, if the clinic confirms bookings by itself. If the doctor approves bookings or this service, it still waits for that |
| What happens after a rejected receipt? | The patient gets a message and can send another, 3 in all. The time stays theirs until the clinic cancels |
| When does a patient get the money back? | Always when the clinic cancels, and when the patient cancels in time. After the deadline, or if they do not come, as the clinic's setting says and as the patient read before booking. "Keep" is for everything they transferred, also a full price. A patient who checks in and leaves is treated like one who did not come. Bookings by the reception and bookings without a deposit are always paid back, because those patients did not read this rule |
| Cash or the original method? | The original method is suggested, and cash is possible. For cash the patient signs a paper that the clinic keeps. **To decide:** whether a photo of it must be uploaded |
| Who can record a refund? | The doctor only. While a receipt waits, nothing else can be recorded for that appointment. Receptionists with the permission can accept, reject and record payments |
| Where do amounts on top of the price go? | "Extra charges" in the details of the appointment: a text and an amount, for a confirmed or completed visit or follow-up. The doctor adds them, and receptionists who may record payments. The patient sees only the sum. A mistake is removed with a reason and stays in the list; if it was paid, the money goes back first. What was paid for a charge before a cancellation follows the same rule as the deposit |
| Where does an advance for an operation go? | Book the operation, then "Record the payment" on that booking with any amount up to its price. It counts for the price, and the rest is paid later |
| What if a wallet or InstaPay reaches its limit? | The doctor can pause an account with one press, and can write a monthly limit for it. Nabda adds up the transfers that the clinic confirmed this month, warns from 80%, and hides the account from patients until the next month when the limit is reached. Receipts that wait do not count, so an account can go a little over. While patients see no account, they book without a deposit. **To decide:** whether the doctor also gets a notification |
| Does Nabda take part in the transfer? | No. Patients pay the doctor directly |

## 20. Patient accounts

| Question | For now |
|---|---|
| Must a patient have an account? | No. It is free, and only shows the patient's bookings in one place and fills in the name and number of the next booking |
| How does a patient sign in? | Mobile number and password. A code to the number is needed for a new account and for a forgotten or new password. Until the code is right, the pages say nothing about whether the number has an account |
| Does a signed-in patient still need a code to book? | Yes. A code for every booking is the rule against fake bookings. **To decide:** whether to skip it for signed-in patients, which also saves messages |
| Which bookings appear? | Those with the same number and the same name. Families share numbers, so other names are not shown. A booking under another name of the same number is added with its booking number |
| How long does a login last? | 2 hours, or 30 days when the patient chooses to stay signed in. A new password signs out every device |
| What if the patient changes their number? | They make a new account with it. The clinic's records are not changed |
| What if a phone company gives the number to someone else? | The new owner can take over the account with a code, as with any service based on a number. **To decide:** whether an account unused for a year should be closed |
| Is a robot check needed? | Not now. Codes have the limits of section 9, and the pages allow 30 requests per 5 minutes from one address |
| Can a patient delete the account? | Not by themselves. They contact Nabda. Medical records stay with the clinic, see section 6 |

## 21. Procedures

| Question | For now |
|---|---|
| What can a doctor ask of a patient? | Lowest and highest age, men or women only, a referral, and texts for preparation, documents and tests. Patients read them on the doctor's page |
| Who checks them? | The server, when the reception books. It cannot book past them. The doctor can change the procedure. Patients cannot book a procedure themselves, so it has no deposit |
| Is a referral uploaded? | No. The patient says that they have it and brings it. **To decide:** whether to ask for a photo of it, which would be medical data |
| When may a doctor limit a procedure to men or women? | Only with a medical reason, which patients also read. Nobody at Nabda reviews it. **To decide:** whether platform staff should |
| What is kept of the answers? | Only what the procedure asked, with the appointment: the age and whether the patient is a man or a woman. The approved consent text should name them |
| What if the doctor changes a procedure later? | Appointments and times that are already kept stay as they were |

## 22. The doctor is away

| Question | For now |
|---|---|
| Are appointments cancelled when the doctor adds leave? | No. The staff see a list of them, call each patient, and then move or cancel the appointment. They can mark who has been told, and the mark goes when the appointment is moved |

## 23. Security, from the review before launch

| Question | For now |
|---|---|
| What can staff who manage users or roles do? | Give and take only what their own account holds. Only an administrator changes administrators, and one active administrator always remains |
| Can a clinic that is suspended during the day finish its queue? | No. It can only read, as section 13 says. Patients keep their bookings and can still cancel them. **To decide:** whether it may finish that day |
| Does signing out of a patient account end it everywhere? | Only in that browser. Someone who copied the cookie before, on a shared computer, could use it until it ends (2 hours, or 30 days if they stayed signed in). A new password ends all of them. Accepted: the cookie cannot be read by scripts |
| What if a login is refreshed twice within 10 seconds? | Both work, so that two open tabs do not sign each other out. A stolen cookie used in those seconds is not noticed. Accepted |

## 24. Platform screens

| Question | For now |
|---|---|
| Which message texts can platform staff change? | The SMS texts to patients and doctors. A text keeps its placeholders, and the default can be restored. The text of a code is fixed, and WhatsApp texts are approved at the provider |
| Which settings can they change? | 13 limits of bookings, codes and logins, each within safe bounds. No setting turns a protection off |
| What does the audit log show? | Calls of platform staff, without parameters, and the documents they opened. Nothing of what happens inside a clinic |
| How long are logs kept? | Audit and message logs 2 years, the log of who opened documents and patient data for ever. **To decide:** with the legal adviser |
| How does a patient ask about their data? | From their account, or by phone and an employee writes it down. Due after 6 working days, without counting public holidays. An employee does the work by hand |
| What happens when a patient withdraws consent? | The withdrawal is recorded at once, and nothing is deleted. Each new booking asks for consent again. **To decide:** with the legal adviser, whether open bookings are cancelled |

## 25. Medical records

| Question | For now |
|---|---|
| Who writes them? | Only the doctor. A receptionist may be allowed to read them, which is never ticked in advance, and the form warns the doctor |
| Which plans include them? | Writing records: every plan. Files in them: only plans where the platform turns it on. **To decide:** which plans |
| What happens after a change to a smaller plan? | Everything stays readable and files can still be opened. Only new writing stops. A visit written for the wrong patient can still be cancelled |
| What happens when a clinic corrects a patient's name? | The corrected name and the old one, with the same number, both lead to the same patient and the same medical record in that clinic. Other clinics keep the name written there |
| Can a visit be deleted? | No. The doctor cancels it with a reason, and the earlier versions stay |
| Can the patient see them? | Not yet. The spec does not ask for it in this release |
| When may real patient data be stored? | Only after the conditions of spec 25.1. Uploaded files are **not yet encrypted at rest**, which it requires, and the consent text needs a legal review for medical data |

## 26. Follow-ups

| Question | For now |
|---|---|
| Which plans include them? | Every plan (D2), unless the platform turns them off for one |
| What happens after a change to a smaller plan? | Patients keep the follow-ups they were given. New visits give none |
| What does a visit give? | What the doctor's rules were on the day it was completed: number, period, price, duration and payment. Branches, approval and online booking follow the rules of today |
| Do visits from before the doctor turned it on count? | No |
| How long are they valid? | From the day the visit was completed (D4). The date the doctor advises is advice only and must be inside the period |
| Does a missed follow-up count as used? | Yes. A cancelled one can be booked again. **To decide:** whether a missed one should count |
| Can a follow-up be after the last day? | Only if the clinic itself moves one that is already booked |
| What happens when a branch is deleted? | It is taken out of the rules. If it was the only one listed, new visits give no follow-ups until the doctor chooses again |
| Does reception see the date the doctor advised? | Yes, only the date, because they book the follow-up |
| Is consent asked again? | No. The consent of the original visit covers it |
| What about an online follow-up with a deposit? | It waits for the clinic, and the patient sends the receipt from the page of the booking. Its time is kept meanwhile |

## 27. Emergency absence of the doctor

| Question | For now |
|---|---|
| Who records it? | Only the doctor, like the working hours. Receptionists who may see appointments get the list of patients to call, without the reason. **To decide:** whether a receptionist may record it when the doctor phones |
| Which plans include it? | Every plan |
| What happens to the appointments? | Nothing is moved or cancelled by itself. The patient gets a message at once, also at night, and chooses another time or cancels. The clinic can do the same for them |
| What if the patient does not answer? | The booking stays open and the clinic calls. There is no second message and no automatic refund. **To decide:** whether it should be cancelled after some days |
| What does a new time cost? | The old price, and what was paid counts for it |
| How soon must the clinic give the money back? | The clinic sees the refund as due until it records it. **To decide:** a deadline |
| What about patients who are in the clinic already? | They leave the queue and are asked like the others. The doctor is told how many before saving |
| What about a patient who missed their time before the absence began and is not in the clinic? | Nothing changes for them: they count as missed when the session is closed. **To decide:** whether they should be asked too |
| What about a visit that has started? | The doctor finishes it |
| How long can an absence be? | 90 days. For longer, record another one |
| What if the doctor comes back sooner? | Appointments still to come get their old time back, if nobody has decided about them and the time is free |
| What if the clinic is suspended or its subscription ends meanwhile? | The patient can only cancel and ask for the money |

## 28. Notifications in the portal and the patient's account

| Question | For now |
|---|---|
| Who in the clinic is told? | Whoever may see it: bookings need the appointments permission, receipts and refunds need the payments ones. Taking a permission away also hides the older notifications |
| What are they told? | What patients do: a new booking, a receipt, a move, a cancellation, and money to return. Not what the staff do themselves |
| What are platform staff told? | An application, document or page change to review, a subscription payment to check, and a clinic that waits for the final approval. Not privacy requests or reports about pages, which have their own lists |
| How long are they kept? | 90 days |
| Can a user turn some off? | No. **To decide:** whether that is needed |
| Do patients pay with messages for "payment received" and "money returned"? | Patients with an account read them there, and no message is sent. Others get one phone message, which counts for the clinic's plan |
| When is a patient reminded of a follow-up? | Once, from 3 days before the date the doctor advised, or before the last day. Between 9:00 and 21:00, not if one is booked, not when the clinic has used up its messages, and only if the site offers the follow-up at that moment. Clinics that take follow-ups only through reception send none. The text gives only the last day, not that the doctor advised a date |
| Does a guest who registers later see older notifications? | No. Their bookings are in the account |
| Does the doctor keep the notifications from before the clinic opened? | No. They were about the application, which shows its state itself |

## 29. Working without internet

| Question | For now |
|---|---|
| Who can? | Users with the queue or the appointments permission, in all plans, on a browser that the doctor approved |
| Which browsers? | Current Chrome and Edge. Safari may work and is not promised |
| What opens the data? | A PIN of 6 digits, set with internet and the password. Five wrong ones close the data until a new PIN is set, and nothing is lost. After 10 minutes without use the page locks itself |
| Is a PIN enough if the computer is stolen? | Not against an expert who has the whole disk. Clinics should have a Windows password and BitLocker. The doctor should revoke the device at once |
| How long can a device work without internet? | 24 hours from the last download. The page enforces it. The server takes work up to 30 days old, and older work waits for a decision |
| Who books while the internet is down? | One device for each branch, and only the clinic's reserved places. While it is silent for more than 3 minutes these are closed to the other staff, and the website goes on with its own places. The doctor can stop waiting for it |
| No reserved place is left for a patient without an appointment? | They cannot be booked until the internet is back |
| What can the reception do? | Arrivals, calling, urgent cases, patients who leave, and bookings. Starting and finishing a visit, and its notes, are the doctor's |
| Does the doctor see patients whom the reception adds offline? | Not before both have internet again. Two devices do not talk to each other |
| Can a new follow-up be booked offline? | Only as an ordinary booking. The rules of follow-ups need the server |
| Can names or phone numbers be corrected offline? | No |
| What if something changed in the meantime? | Nothing is overwritten. It waits under "Needs a decision", and notes offer both texts |
| **To decide:** unsent work on a revoked device that nobody unlocks | It is deleted with the rest, because revoking is for stolen devices. The list says how much was not sent |
| A user is stopped while their work waits on a device? | It stays there encrypted until the account is active again |

## Decided

| Date | Decision |
|---|---|
| 29 December 2026 | Procedures and operations are booked by the clinic only (reception or doctor), after a consultation. The website shows them without times. Online bookings from before stay valid |
| 29 December 2026 | A doctor cannot be a patient in their own clinic: the phone number of their account is refused there, on the website, in the portal and in offline work. They still book for patients. Someone who shares that number needs another one |
| 29 December 2026 | Extra charges on an appointment are added by the doctor and by receptionists who may record payments |
| 27 December 2026 | Verification codes and other messages go by WhatsApp first, with SMS as the backup |
| 27 December 2026 | A trial release for 3 to 5 doctors comes before the rest of Release 1. See section 9 of the development plan |
| 27 December 2026 | The public site must support SEO. It is built with Razor Pages in `Nabda.Web.Host`, separate from the Angular portal |
| 27 December 2026 | Arabic and English are the only languages |
| 27 December 2026 | Users see the word "doctor" instead of "tenant", in both languages |
