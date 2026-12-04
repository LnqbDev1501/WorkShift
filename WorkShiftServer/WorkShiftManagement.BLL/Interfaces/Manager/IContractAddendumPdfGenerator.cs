using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Interfaces.Manager;

public interface IContractAddendumPdfGenerator
{
    byte[] GeneratePdf(ContractAddendum addendum, EmploymentContract contract, bool isPreview = false);
}
