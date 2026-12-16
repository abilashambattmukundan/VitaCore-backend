using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using VitaCore.Application.Identity;

namespace VitaCore.Api.Identity;

public static class AuthorizationPolicies
{
    public const string UserRead = "identity.user.read";
    public const string UserManage = "identity.user.manage";
    public const string PatientRead = "patient.read";
    public const string PatientManage = "patient.manage";
    public const string FamilyManage = "patient.family.manage";
    public const string RepresentativeManage = "patient.representative.manage";
    public const string InsuranceManage = "insurance.manage";
    public const string ClinicalRead = "clinical.read";
    public const string ClinicalManage = "clinical.manage";
    public const string OrderRead = "order.read";
    public const string OrderCreate = "order.create";
    public const string OrderSubmit = "order.submit";
    public const string OrderDepartmentAccept = "order.department.accept";
    public const string OrderDepartmentExecute = "order.department.execute";
    public const string OrderDepartmentReview = "order.department.review";
    public const string OrderReplace = "order.replace";
    public const string OrderCancel = "order.cancel";
    public const string MedicationSafetyReview = "medication.safety.review";
    public const string MedicationAuthorize = "medication.authorize";
    public const string AllergyRead = "allergy.read";
    public const string AllergyManage = "allergy.manage";
    public const string AllergyVerify = "allergy.verify";
    public const string MedicationReconcile = "medication.reconcile";
    public const string MedicationReconcileReview = "medication.reconcile.review";
    public const string DepartmentRead = "department.read";
    public const string DepartmentManage = "department.manage";
    public const string DepartmentQueueRead = "department.queue.read";
    public const string AdtRead = "adt.read";
    public const string BedRead = "bed.read";
    public const string AdtManage = "adt.manage";
    public const string BedManage = "bed.manage";
    public const string HousekeepingManage = "housekeeping.manage";
    public const string QueueRead = "queue.read";
    public const string QueueCheckIn = "queue.checkin";
    public const string QueueCallNext = "queue.callnext";
    public const string QueueManage = "queue.manage";
    public const string QueueTriage = "queue.triage";
    public const string StaffRead = "workforce.staff.read";
    public const string StaffManage = "workforce.staff.manage";
    public const string ShiftRead = "workforce.shift.read";
    public const string ShiftManage = "workforce.shift.manage";
    public const string AttendanceRead = "workforce.attendance.read";
    public const string AttendanceManage = "workforce.attendance.manage";
    public const string LeaveReview = "workforce.leave.review";
    public const string AccountRead = "account.read";
    public const string AccountManage = "account.manage";
    public const string PeriodRead = "account.period.read";
    public const string PeriodManage = "account.period.manage";
    public const string JournalRead = "account.journal.read";
    public const string JournalCreate = "account.journal.create";
    public const string JournalPost = "account.journal.post";
    public const string JournalReverse = "account.journal.reverse";
    public const string TrialBalanceRead = "account.trial-balance.read";
    public const string ProcurementRead = "procurement.read";
    public const string ProcurementManage = "procurement.manage";
    public const string VendorReview = "procurement.vendor.review";
    public const string RequisitionCreate = "procurement.requisition.create";
    public const string RequisitionSubmit = "procurement.requisition.submit";
    public const string RequisitionReview = "procurement.requisition.review";
    public const string PurchaseOrderCreate = "procurement.purchase-order.create";
    public const string PurchaseOrderIssue = "procurement.purchase-order.issue";
    public const string GoodsReceiptRecord = "procurement.goods-receipt.record";
    public const string SupplierInvoiceRead = "procurement.invoice.read";
    public const string SupplierInvoiceCapture = "procurement.invoice.capture";
    public const string SupplierInvoiceMatch = "procurement.invoice.match";
    public const string SupplierInvoiceApprove = "procurement.invoice.approve";
    public const string SupplierInvoiceJournalHandoff = "procurement.invoice.journal-handoff";
    public const string SupplierInvoiceExceptionResolve = "procurement.invoice.exception-resolve";

    public static void AddVitaCorePolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            Add(options, UserRead, "IDENTITY.USER_READ", "IDENTITY.USER_MANAGE");
            Add(options, UserManage, "IDENTITY.USER_MANAGE");
            Add(options, PatientRead, "PATIENT.READ", "PATIENT.MANAGE");
            Add(options, PatientManage, "PATIENT.MANAGE");
            Add(options, FamilyManage, "PATIENT.FAMILY_MANAGE");
            Add(options, RepresentativeManage, "PATIENT.REPRESENTATIVE_MANAGE");
            Add(options, InsuranceManage, "INSURANCE.MANAGE");
            Add(options, ClinicalRead, "CLINICAL.READ", "CLINICAL.MANAGE");
            Add(options, ClinicalManage, "CLINICAL.MANAGE");
            Add(options, OrderRead, "ORDER.READ");
            Add(options, OrderCreate, "ORDER.CREATE");
            Add(options, OrderSubmit, "ORDER.SUBMIT");
            Add(options, OrderDepartmentAccept, "ORDER.DEPARTMENT_ACCEPT");
            Add(options, OrderDepartmentExecute, "ORDER.DEPARTMENT_EXECUTE");
            Add(options, OrderDepartmentReview, "ORDER.DEPARTMENT_REVIEW");
            Add(options, OrderCancel, "ORDER.CANCEL");
        AddAll(options, OrderReplace, "ORDER.REPLACE", "ORDER.CANCEL", "ORDER.CREATE");
            Add(options, MedicationSafetyReview, "MEDICATION.SAFETY_REVIEW");
            Add(options, MedicationAuthorize, "MEDICATION.AUTHORIZE");
            Add(options, AllergyRead, "ALLERGY.READ", "ALLERGY.MANAGE", "ALLERGY.VERIFY");
            Add(options, AllergyManage, "ALLERGY.MANAGE");
            Add(options, AllergyVerify, "ALLERGY.VERIFY");
            Add(options, MedicationReconcile, "MEDICATION.RECONCILE");
            Add(options, MedicationReconcileReview, "MEDICATION.RECONCILE_REVIEW");
            Add(options, DepartmentRead, "DEPARTMENT.READ", "DEPARTMENT.MANAGE");
            Add(options, DepartmentManage, "DEPARTMENT.MANAGE");
            Add(options, DepartmentQueueRead, "ORDER.DEPARTMENT_QUEUE_READ");
            Add(options, AdtRead, "ADT.READ", "ADT.MANAGE");
            Add(options, BedRead, "ADT.READ", "ADT.MANAGE", "BED.READ", "BED.MANAGE", "HOUSEKEEPING.MANAGE");
            Add(options, AdtManage, "ADT.MANAGE");
            Add(options, BedManage, "BED.MANAGE");
            Add(options, HousekeepingManage, "HOUSEKEEPING.MANAGE");
            AddAll(options, QueueRead, "QUEUE.READ", "PATIENT.READ", "DEPARTMENT.READ");
            AddAll(options, QueueCheckIn, "QUEUE.CHECK_IN", "PATIENT.READ", "DEPARTMENT.READ");
            AddAll(options, QueueCallNext, "QUEUE.CALL_NEXT", "PATIENT.READ", "DEPARTMENT.READ");
            AddAll(options, QueueManage, "QUEUE.MANAGE", "PATIENT.READ", "DEPARTMENT.READ");
            AddAll(options, QueueTriage, "QUEUE.TRIAGE", "PATIENT.READ", "DEPARTMENT.READ");
            Add(options, StaffRead, "STAFF.READ", "STAFF.MANAGE");
            Add(options, StaffManage, "STAFF.MANAGE");
            Add(options, ShiftRead, "SHIFT.READ", "SHIFT.MANAGE");
            Add(options, ShiftManage, "SHIFT.MANAGE");
            Add(options, AttendanceRead, "ATTENDANCE.READ", "ATTENDANCE.MANAGE");
            Add(options, AttendanceManage, "ATTENDANCE.MANAGE");
            AddAll(options, LeaveReview, "WORKFORCE.LEAVE_REVIEW", "STAFF.READ");
            Add(options, AccountRead, "ACCOUNT.READ", "ACCOUNT.MANAGE");
            Add(options, AccountManage, "ACCOUNT.MANAGE");
            Add(options, PeriodRead, "PERIOD.READ", "PERIOD.MANAGE");
            Add(options, PeriodManage, "PERIOD.MANAGE");
            Add(options, JournalRead, "JOURNAL.READ", "JOURNAL.CREATE", "JOURNAL.POST", "JOURNAL.REVERSE");
            Add(options, JournalCreate, "JOURNAL.CREATE");
            Add(options, JournalPost, "JOURNAL.POST");
            Add(options, JournalReverse, "JOURNAL.REVERSE");
            AddAll(options, TrialBalanceRead, "ACCOUNT.READ", "JOURNAL.READ", "TRIAL_BALANCE.READ");
            Add(options, ProcurementRead, "PROCUREMENT.READ", "PROCUREMENT.MANAGE", "REQUISITION.CREATE", "REQUISITION.SUBMIT", "REQUISITION.REVIEW", "PURCHASE_ORDER.CREATE", "PURCHASE_ORDER.ISSUE", "GOODS_RECEIPT.RECORD", "VENDOR.REVIEW");
            Add(options, ProcurementManage, "PROCUREMENT.MANAGE");
            Add(options, VendorReview, "VENDOR.REVIEW");
            Add(options, RequisitionCreate, "REQUISITION.CREATE");
            Add(options, RequisitionSubmit, "REQUISITION.SUBMIT");
            AddAll(options, RequisitionReview, "REQUISITION.REVIEW", "PROCUREMENT.READ");
            Add(options, PurchaseOrderCreate, "PURCHASE_ORDER.CREATE");
            Add(options, PurchaseOrderIssue, "PURCHASE_ORDER.ISSUE");
            Add(options, GoodsReceiptRecord, "GOODS_RECEIPT.RECORD");
            Add(options, SupplierInvoiceRead, "PROCUREMENT.READ", "PROCUREMENT.MANAGE", "SUPPLIER_INVOICE.READ", "SUPPLIER_INVOICE.CAPTURE", "SUPPLIER_INVOICE.MATCH", "SUPPLIER_INVOICE.APPROVE");
            Add(options, SupplierInvoiceCapture, "SUPPLIER_INVOICE.CAPTURE");
            Add(options, SupplierInvoiceMatch, "SUPPLIER_INVOICE.MATCH");
            AddAll(options, SupplierInvoiceApprove, "SUPPLIER_INVOICE.APPROVE", "PROCUREMENT.READ");
            AddAll(options, SupplierInvoiceJournalHandoff, "SUPPLIER_INVOICE.JOURNAL_HANDOFF", "JOURNAL.CREATE", "ACCOUNT.READ");
            Add(options, SupplierInvoiceExceptionResolve, "SUPPLIER_INVOICE.EXCEPTION_RESOLVE");
        });
    }

    private static void Add(AuthorizationOptions options, string name, params string[] permissions) =>
        options.AddPolicy(name, policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(context => permissions.Any(permission => HasPermission(context, permission))));

    private static void AddAll(AuthorizationOptions options, string name, params string[] permissions) =>
        options.AddPolicy(name, policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(context => permissions.All(permission => HasPermission(context, permission))));

    private static bool HasPermission(AuthorizationHandlerContext context, string permission)
    {
        if (context.Resource is not HttpContext http ||
            http.Items[typeof(AccessSnapshot).FullName!] is not AccessSnapshot access) return false;
        var selected = http.Request.Headers["X-Organization-Id"].FirstOrDefault();
        if (!Guid.TryParse(selected, out var organizationId)) return false;
        var routeOrganization = http.Request.RouteValues["organizationId"]?.ToString();
        if (!string.IsNullOrWhiteSpace(routeOrganization) &&
            (!Guid.TryParse(routeOrganization, out var routeOrganizationId) || routeOrganizationId != organizationId)) return false;
        return access.Organizations.Any(x => x.OrganizationId == organizationId &&
            x.Permissions.Contains(permission, StringComparer.Ordinal));
    }
}