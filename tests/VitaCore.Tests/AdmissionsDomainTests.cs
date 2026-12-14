using VitaCore.Domain.Admissions;
using Xunit;

namespace VitaCore.Tests;

public sealed class AdmissionsDomainTests
{
    [Fact]
    public void Bed_lifecycle_requires_cleaning_before_becoming_available()
    {
        var bed = new HospitalBed(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "B-101", "101", "STANDARD");

        Assert.Equal(HospitalBedStatuses.Available, bed.StatusCode);
        bed.Occupy();
        Assert.Equal(HospitalBedStatuses.Occupied, bed.StatusCode);
        Assert.Throws<InvalidOperationException>(() => bed.MarkClean());
        Assert.Throws<ArgumentException>(() => bed.SetUnavailable(HospitalBedStatuses.Occupied));
        bed.BeginCleaning();
        Assert.Equal(HospitalBedStatuses.Cleaning, bed.StatusCode);
        bed.MarkClean();
        Assert.Equal(HospitalBedStatuses.Available, bed.StatusCode);
        Assert.Equal(4, bed.Version);
    }

    [Fact]
    public void Bed_maintenance_and_reservation_are_not_occupancy_transitions()
    {
        var bed = new HospitalBed(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "B-102", "102", "ISOLATION");

        bed.SetUnavailable(HospitalBedStatuses.Maintenance);
        Assert.Equal(HospitalBedStatuses.Maintenance, bed.StatusCode);
        Assert.Throws<InvalidOperationException>(() => bed.Occupy());
        bed.ReturnToAvailable();
        bed.SetUnavailable(HospitalBedStatuses.Reserved);
        bed.ReturnToAvailable();
        Assert.Equal(HospitalBedStatuses.Available, bed.StatusCode);
    }

    [Fact]
    public void Admission_transfer_and_discharge_are_versioned_and_ordered()
    {
        var admission = new PatientAdmission(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ADM-001", "Inpatient treatment",
            "idempotency-001");
        var originalVersion = admission.Version;

        admission.Transfer(Guid.NewGuid(), Guid.NewGuid(), "Higher level of care required.");
        Assert.Equal(originalVersion + 1, admission.Version);
        Assert.Equal(PatientAdmissionStatuses.Admitted, admission.StatusCode);

        var actor = Guid.NewGuid();
        admission.RequestDischarge(actor, "Clinically cleared for discharge.");
        Assert.Equal(PatientAdmissionStatuses.DischargePending, admission.StatusCode);
        Assert.Equal(actor, admission.DischargeRequestedByIdentityId);
        Assert.Throws<InvalidOperationException>(() =>
            admission.Transfer(Guid.NewGuid(), Guid.NewGuid(), "Transfer after discharge request."));
        admission.CompleteDischarge(Guid.NewGuid());
        Assert.Equal(PatientAdmissionStatuses.Discharged, admission.StatusCode);
        Assert.NotNull(admission.DischargedAtUtc);
    }

    [Fact]
    public void Admission_requires_reason_number_and_idempotency_key()
    {
        Assert.Throws<ArgumentException>(() => new PatientAdmission(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), " ", "Reason", "key"));
        Assert.Throws<ArgumentException>(() => new PatientAdmission(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ADM-002", " ", "key"));
        Assert.Throws<ArgumentException>(() => new PatientAdmission(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ADM-003", "Reason", " "));
    }
}
