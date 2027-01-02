# COBIT guide

COBIT is the contractor's edition of ARTO. It prices tenders that an engineer's office issues from ARTO, and keeps
your company details, rate lists and bids on your own computer. It works offline; sign-in is optional.

Company details and clients are under **Company**. Users, backup and network sharing are under **Administration**, which only an administrator sees once sign-in is on. They work as in [ARTO](manual.md#administration).

Its data is kept apart from ARTO's, in `%LOCALAPPDATA%\ESTI-Builder`.

## Set up

1. **Company > Company profile** — enter your firm's name, address, GSTIN, PAN, registration class and validity, logo and engineers.
2. **Company > Clients** — add the engineers' offices and clients you bid to.
3. **Rates > My rate lists** — import a CSV or enter your rates, then publish version 1. **Blank template…** writes a CSV of the
   schedule of rates for you to fill in. Publishing again adds a version; earlier versions are kept.

## Price a tender

1. **File > Open tender…** and choose the `.estitender` file you received. It becomes a project in your company. A tender with the
   same project code as a project you already have, such as a later revision, goes into that project.
2. **Project > Tenders and bids** shows the due date and instructions. Choose **Price bid**.
3. Enter your bidder name. Choose **Apply my rates** to fill empty rates from a rate list version. Rates match on work code and
   unit; items without a match stay empty for you to price.
4. For any item, open **Remarks and measurement sheet** to write remarks, propose a specification change or an omission, and
   change or add measurement rows. **Add an item** covers work the tender missed.
5. **Save draft** keeps the bid in the project. **Submit bid…** writes the `.estibid` file to send to the issuer. Files are [signed](manual.md#signed-files-between-companies) with your company's key, and the bid is encrypted so that only the issuing office can open it. Your bid stays in the project; the file cannot be opened again by you.
A project made from a tender has its own steps: price, submit, record the result, agreement, schedule and RA bills. When you set a tender to **Won**, **Set up agreement** turns your bid rates into a draft schedule of quantities.

Running bills list additional quantities and additional items separately, for you to attach to your own bill. See [Running bills](manual.md#running-bills).

## Deviations and extra items

Raise work outside your agreement under **Project → Execution → Deviations and extra items** and send it to the engineer's office. See [Deviations and extra items](manual.md#deviations-and-extra-items).

## Sharing projects on the office network

**File → Office server** connects to COBIT on your main PC, so that several PCs can work on the same projects one at a time. See [Sharing projects on the office network](manual.md#sharing-projects-on-the-office-network). On the main PC, start sharing under **Administration, Network sharing**. If ARTO shares its own company on the same PC, give COBIT another port.

## Sync with the phone

COBIT on the phone and COBIT on this PC can keep the same projects. Both have to be on the same Wi-Fi.

1. On the phone, open **More → Use on PC** and start it. It shows an address and a code.
2. On this PC, open **File → Phone**, enter both and choose **Connect**. Compare the fingerprint with the one on the phone.
3. After that they sync by themselves while COBIT is open here and **Use on PC** is on. **Sync now** does it at once. If the phone gets another address, enter that one; the code is not needed again.

Projects and clients go both ways. The details of a project that is on both are changed on this PC. Your frozen agreements go to the phone with their rates. Estimates, rate lists, material lists and agreements made on the phone stay there.

### Bills from the phone

1. Freeze your rates under **Schedule of quantities**. The agreement is on the phone after the next sync.
2. On the phone, open the agreement, choose **New bill**, measure it and choose **Send to office**. The bill goes without rates.
3. In the project, open **Execution, Site records** and choose **Take into RA bills**, or **Return to site** with a note. Once taken, the bill cannot be changed on the phone.

The phone rounds each row to two decimals, so its amount can differ slightly. The amount on the desktop stands.
