using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    [TestClass]
    public class SignedByTests
    {
        [DataRow("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US", "Microsoft Corporation")]
        [DataRow("CN=Sample, O=\"Sample, Inc.\", C=US", "Sample, Inc.")]
        [DataRow("SERIALNUMBER=12, OID.2.5.4.15=Private Organization, O=Sample Ltd", "Sample Ltd")]
        [DataRow("CN=\"x, O=Microsoft Corporation, y\", O=Somebody Else", "Somebody Else")]
        [DataRow("O=\"x, O=Microsoft Corporation, y\"", "x, O=Microsoft Corporation, y")]
        [DataRow("CN=\"say \"\", O=Microsoft Corporation, \"\" twice\", C=US", "say \", O=Microsoft Corporation, \" twice")]
        [DataRow("CN=O=Microsoft Corporation", "O=Microsoft Corporation")]
        [DataRow("CN=Sam Sample, L=Leeds, C=GB", "Sam Sample")]
        [DataRow("L=Leeds, C=GB", null)]
        [DataRow("", null)]
        [DataRow((string)null, null)]
        [DataTestMethod]
        public void OnlyTheRealCompanyCounts(string subject, string company) => Assert.AreEqual(company, SignedBy.Company(subject));
    }
}
