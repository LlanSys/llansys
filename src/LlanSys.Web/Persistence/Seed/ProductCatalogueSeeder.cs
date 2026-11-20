using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Persistence.Seed;

/// <summary>
/// Inserts the initial LlanSys catalogue if a product slug is missing. Existing (possibly edited) products are never overwritten.
/// Pricing figures are placeholders for the owner to confirm before launch.
/// </summary>
public sealed class ProductCatalogueSeeder(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Products.Select(p => p.Slug).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();

        foreach (var product in Build(now).Where(p => !existing.Contains(p.Slug)))
        {
            product.Publish(now);
            db.Products.Add(product);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static IEnumerable<Product> Build(DateTimeOffset now)
    {
        var ed = Product.Create(
            "llaned",
            "LlanEd",
            "Mark a stack of scripts in an evening, not a week.",
            "AI-assisted marking for lecturers and teachers: scan or upload bulk exam scripts, mark against your rubric, and send every learner specific feedback.",
            "A lecturer with 300 scripts spends weeks marking, feedback ends up as a single number, and moderation is painful. LlanEd reads handwritten and typed scripts, suggests marks against your marking scheme, and lets you confirm or adjust each one — you stay the examiner.",
            "Universities, colleges, TVETs and secondary schools",
            "#7c3aed",
            "school",
            ProductStatus.Beta,
            1,
            "llaned",
            true,
            now);
        ed.SetContent(
            [
                new("Bulk script capture", "Scan with a phone or upload PDFs; scripts are split per student and question automatically.", "scan"),
                new("Rubric-guided marking", "Suggested marks per question with the reasoning shown, mapped to your marking scheme.", "rubric"),
                new("Personal feedback", "Each learner gets specific comments on what they missed and how to improve.", "chat"),
                new("Moderation & analytics", "Question difficulty, mark distribution and outliers for internal and external moderation.", "chart"),
                new("Export anywhere", "Push marks to Excel, your LMS or student portal.", "export")
            ],
            [
                new("Script capture", "Mobile and scanner capture with OCR for handwriting.", ProductStatus.Beta),
                new("Marking assistant", "Rubric-based mark suggestions with examiner sign-off.", ProductStatus.Beta),
                new("Feedback studio", "Bulk personalised feedback via email, SMS or PDF.", ProductStatus.ComingSoon)
            ],
            [
                new("Starter", 0m, "per month", "Try LlanEd on a single class.", ["Up to 50 scripts / month", "1 marker", "Excel export"], false),
                new("Lecturer", 2500m, "per month", "For individual lecturers and teachers.", ["Up to 1,000 scripts / month", "Feedback studio", "Analytics"], true),
                new("Institution", null, "custom", "Departments and whole institutions.", ["Unlimited scripts", "Moderation workflow", "LMS integration", "SSO"], false)
            ],
            [
                new("Does LlanEd replace the examiner?", "No. It suggests marks and feedback; you confirm or change every mark before release."),
                new("Can it read handwriting?", "Yes, typical exam handwriting. Scripts it is unsure about are flagged for manual marking."),
                new("Where is student data stored?", "Data is processed in line with the Kenya Data Protection Act 2019 and never used to train public models.")
            ]);

        var pay = Product.Create(
            "llanpay",
            "LlanPay",
            "Collect, reconcile and pay out — M-Pesa, cards and bank in one place.",
            "A payments layer for Kenyan businesses: accept M-Pesa, cards and bank transfers, reconcile them to invoices automatically, and run bulk payouts with approvals.",
            "Businesses juggle Paybill statements, bank exports and spreadsheets to work out who has paid. Fees, rent and contributions are chased manually, and paying casuals or suppliers means typing numbers one by one. LlanPay brings every channel into one ledger and matches payments to what is owed.",
            "SMEs, schools, chamas, landlords, Saccos and every LlanSys product",
            "#059669",
            "wallet",
            ProductStatus.Beta,
            2,
            "llanpay",
            true,
            now);
        pay.SetContent(
            [
                new("One ledger for all channels", "M-Pesa Paybill/Till, card and bank payments land in one view.", "merge"),
                new("Auto-reconciliation", "Payments matched to invoices, students, tenants or members by reference and amount.", "check"),
                new("Payment links & invoices", "Send a link by SMS or WhatsApp; customers pay with M-Pesa or card.", "link"),
                new("Bulk payouts", "Pay staff, casuals and suppliers in one batch with maker-checker approval.", "send"),
                new("Built into LlanSys", "Powers payments in LlanPOS, LlanSacco, LlanHealth, LlanPharm and LlanAssure.", "puzzle")
            ],
            [
                new("LlanPay Collect", "Unified collections and automatic reconciliation.", ProductStatus.Beta),
                new("LlanPay Fees", "Fee and contribution collection for schools, chamas, churches and landlords with reminders and receipts.", ProductStatus.ComingSoon),
                new("LlanPay Payouts", "Bulk B2C disbursements and payroll with statutory deductions.", ProductStatus.ComingSoon),
                new("LlanPay Credit", "Merchant working-capital credit based on sales history, through licensed lending partners.", ProductStatus.ComingSoon)
            ],
            [
                new("Collect", 0m, "per month", "Pay only per transaction.", ["Paybill / Till integration", "Auto-reconciliation", "Payment links"], true),
                new("Business", 3500m, "per month", "Collections plus payouts.", ["Everything in Collect", "Bulk payouts", "Approvals", "Accounting export"], false)
            ],
            [
                new("Does LlanPay hold my money?", "No. Funds settle directly to your own Paybill, Till or bank account; LlanPay reads and reconciles them."),
                new("Which channels are supported?", "M-Pesa (Daraja), card payments through a licensed gateway, and bank transfers via statement import or bank API.")
            ]);

        var pos = Product.Create(
            "llanpos",
            "LlanPOS",
            "Sell faster, count stock less, see profit daily.",
            "A point-of-sale system for shops, supermarkets, hardware stores and restaurants, with M-Pesa checkout, inventory and eTIMS-ready receipts.",
            "Owners cannot see what sold, what was stolen and what is running out until month-end. LlanPOS gives every till M-Pesa checkout, live stock and daily profit, from one branch to many.",
            "Retail shops, supermarkets, hardware, restaurants and multi-branch businesses",
            "#ea580c",
            "store",
            ProductStatus.Beta,
            3,
            "llanpos",
            true,
            now);
        pos.SetContent(
            [
                new("Fast checkout", "Barcode, search or quick keys; cash, M-Pesa STK push and card.", "cart"),
                new("Live inventory", "Stock levels, reorder alerts and transfers between branches.", "boxes"),
                new("KRA eTIMS-ready", "Tax-compliant receipts and invoices.", "receipt"),
                new("Works offline", "Keep selling when the internet drops; syncs when back.", "wifi"),
                new("Owner dashboard", "Daily sales, margins and staff performance on your phone.", "chart")
            ],
            [
                new("Retail", "Shops, supermarkets and hardware.", ProductStatus.Beta),
                new("Hospitality", "Tables, kitchen tickets and split bills.", ProductStatus.ComingSoon)
            ],
            [
                new("Single till", 1500m, "per month", "One shop, one till.", ["Checkout & receipts", "Inventory", "M-Pesa checkout"], false),
                new("Business", 4000m, "per month", "Up to 3 tills.", ["Everything in Single till", "Owner dashboard", "Staff roles"], true),
                new("Multi-branch", null, "custom", "Chains and franchises.", ["Unlimited tills", "Branch transfers", "Central reporting"], false)
            ],
            [new("Do I need special hardware?", "No. LlanPOS runs on a tablet, laptop or Android POS device; barcode scanners and receipt printers are optional.")]);

        var sacco = Product.Create(
            "llansacco",
            "LlanSacco",
            "Run your Sacco on one trusted system.",
            "Core Sacco management: membership, savings, shares, loans, guarantors, dividends and SASRA reporting, with a member app and M-Pesa integration.",
            "Many Saccos run on spreadsheets or ageing desktop software, so members wait days for statements and loan decisions, and SASRA returns take weeks to prepare.",
            "Deposit-taking and non-deposit-taking Saccos, chamas and investment groups",
            "#0d9488",
            "bank",
            ProductStatus.Beta,
            4,
            "llansacco",
            true,
            now);
        sacco.SetContent(
            [
                new("Members & shares", "Registration, KYC, nominees, shares and savings accounts.", "users"),
                new("Loans & guarantors", "Products, eligibility, guarantor checks, appraisal and repayment schedules.", "loan"),
                new("M-Pesa integration", "Deposits and repayments posted automatically via LlanPay.", "phone"),
                new("Accounting & dividends", "General ledger, interest and dividend computation.", "ledger"),
                new("Regulatory reporting", "SASRA-ready returns and audit trail.", "shield")
            ],
            [
                new("Back office", "Staff portal for membership, loans and accounting.", ProductStatus.Beta),
                new("Member app", "Statements, loan applications and guarantor approvals on mobile.", ProductStatus.ComingSoon)
            ],
            [new("Per member", null, "custom", "Priced by active members.", ["All modules", "Data migration", "Training"], true)],
            [new("Can you migrate our existing data?", "Yes. We migrate members, balances and loan history and reconcile them with you before go-live.")]);

        var assure = Product.Create(
            "llanassure",
            "LlanAssure",
            "Every client, policy and renewal — never missed again.",
            "A practice-management system for insurance agents and brokers: clients, policies, renewals, claims follow-up and commission tracking.",
            "Agents lose commission when renewals slip, and brokers reconcile commission statements from many underwriters by hand.",
            "Independent agents, agencies and brokerage firms",
            "#2563eb",
            "shield",
            ProductStatus.Beta,
            5,
            "llanassure",
            true,
            now);
        assure.SetContent(
            [
                new("Client & policy book", "Every client, policy, vehicle and document in one place.", "folder"),
                new("Renewal engine", "Automatic SMS, email and WhatsApp reminders before expiry.", "bell"),
                new("Claims follow-up", "Track claims through underwriters to settlement.", "clipboard"),
                new("Commission tracking", "Expected vs received commission per underwriter.", "coins"),
                new("Premium collection", "Collect premiums via LlanPay links.", "wallet")
            ],
            [],
            [
                new("Agent", 1500m, "per month", "For individual agents.", ["Up to 500 policies", "Renewal reminders"], true),
                new("Brokerage", null, "custom", "Teams and brokerage firms.", ["Unlimited policies", "Commission reconciliation", "Team roles"], false)
            ],
            []);

        var health = Product.Create(
            "llanhealth",
            "LlanHealth",
            "A hospital information system built for Kenyan facilities.",
            "HMIS for clinics, health centres and hospitals: registration, triage, consultation, lab, pharmacy, billing, SHA claims and reporting.",
            "Patients repeat their history at every desk, paper files go missing, and insurance claims are rejected for incomplete documentation.",
            "Clinics, medical centres, nursing homes and hospitals",
            "#dc2626",
            "heart",
            ProductStatus.ComingSoon,
            6,
            "llanhealth",
            false,
            now);
        health.SetContent(
            [
                new("Patient journey", "Registration → triage → consultation → lab → pharmacy → billing in one flow.", "route"),
                new("Clinical records", "Structured notes, diagnoses (ICD-11), prescriptions and results.", "file"),
                new("Billing & SHA claims", "Cash, insurance and SHA claims with required documentation.", "receipt"),
                new("Queue management", "Live queues per department.", "queue"),
                new("Reporting", "MOH reports and management dashboards.", "chart")
            ],
            [],
            [new("Per facility", null, "custom", "Priced by facility size.", ["All modules", "Training", "Support"], true)],
            []);

        var pharm = Product.Create(
            "llanpharm",
            "LlanPharm",
            "Pharmacy stock, sales and compliance under control.",
            "Pharmacy management for retail and hospital pharmacies: batch and expiry tracking, prescription dispensing, sales and supplier orders.",
            "Expired stock eats margin, controlled drugs need careful records, and stock-outs send customers to the competitor next door.",
            "Retail pharmacies, chains and hospital pharmacies",
            "#16a34a",
            "pill",
            ProductStatus.ComingSoon,
            7,
            "llanpharm",
            false,
            now);
        pharm.SetContent(
            [
                new("Batch & expiry tracking", "FEFO dispensing and early expiry alerts.", "calendar"),
                new("Prescription dispensing", "Dispense against prescriptions with dosage labels.", "pill"),
                new("Point of sale", "M-Pesa checkout and insurance sales.", "cart"),
                new("Smart reordering", "Reorder suggestions from sales velocity.", "refresh"),
                new("Compliance records", "Controlled-drug registers ready for PPB inspection.", "shield")
            ],
            [],
            [new("Per branch", null, "custom", "Priced per branch.", ["All modules", "Training"], true)],
            []);

        return [ed, pay, pos, sacco, assure, health, pharm];
    }
}
