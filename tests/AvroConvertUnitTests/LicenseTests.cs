using AwesomeAssertions;
using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using SolTechnology.Avro;
using NUnit.Framework;

namespace AvroConvertUnitTests
{
    // The licence and its once-per-process notice are static: any other test that serializes can write the notice
    // between a reset and the act, so the whole fixture runs alone (a method-level attribute only orders its siblings).
    [NonParallelizable]
    public class LicenseTests
    {
        private static readonly ECDsa SigningKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private static readonly byte[] PublicKey = SigningKey.ExportSubjectPublicKeyInfo();

        [OneTimeTearDown]
        public static void DisposeSigningKey() => SigningKey.Dispose();

        private static string IssueKey(string payloadJson, ECDsa signer = null)
        {
            var signedPart = "AVC1." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payloadJson));
            var signature = (signer ?? SigningKey).SignData(Encoding.ASCII.GetBytes(signedPart), HashAlgorithmName.SHA256);
            return signedPart + "." + Base64Url.EncodeToString(signature);
        }

        private const string Payload = """{"id":"AVC-2026-7K3M9Q","licensee":"Acme Ltd.","product":"avroconvert","plan":"business","issued":"2026-10-08","expires":"2027-10-08"}""";

        [Test]
        public void Parse_ValidKey_ExposesPayloadAndVerifiesSignature()
        {
            var license = AvroLicense.Parse(IssueKey(Payload), PublicKey);

            license.Kind.Should().Be(AvroLicenseKind.Commercial);
            license.Id.Should().Be("AVC-2026-7K3M9Q");
            license.Licensee.Should().Be("Acme Ltd.");
            license.Plan.Should().Be("business");
            license.ValidUntil.Should().Be(new DateOnly(2027, 10, 8));
            license.IsSignatureValid.Should().BeTrue();
            license.Products.Should().Equal("avroconvert");
            license.ToString().Should().Be("Commercial (Acme Ltd., AVC-2026-7K3M9Q, valid until 2027-10-08)");
            AvroConvert.LicenseNotice(license, new DateOnly(2026, 10, 8)).Should().BeNull();
        }

        [Test]
        public void Parse_BundleKey_CoversAvroConvert()
        {
            var bundle = Payload.Replace("\"product\":\"avroconvert\"", "\"product\":\"datalake-iceberg\",\"products\":[\"datalake-iceberg\",\"avroconvert\"]");

            var license = AvroLicense.Parse(IssueKey(bundle), PublicKey);

            license.Products.Should().Equal("datalake-iceberg", "avroconvert");
            AvroConvert.LicenseNotice(license, new DateOnly(2026, 10, 8)).Should().BeNull();
        }

        [TestCase("\"product\":\"datalake-iceberg\"", "is for datalake-iceberg, not for AvroConvert")]
        [TestCase("\"product\":\"datalake-iceberg\",\"products\":[\"datalake-iceberg\"]", "is for datalake-iceberg, not for AvroConvert")]
        [TestCase("\"plan\":\"none\"", "is for no product, not for AvroConvert")]
        public void Parse_KeyForAnotherProduct_GivesNotice(string productJson, string notice)
        {
            var other = Payload.Replace("\"product\":\"avroconvert\"", productJson);

            var license = AvroLicense.Parse(IssueKey(other), PublicKey);

            license.IsSignatureValid.Should().BeTrue();
            AvroConvert.LicenseNotice(license, new DateOnly(2026, 10, 8)).Should().Contain(notice);
        }

        [Test]
        public void FreeLicences_CoverAvroConvertWithoutProducts()
        {
            AvroLicense.SmallBusiness.Products.Should().BeEmpty();
            AvroConvert.LicenseNotice(AvroLicense.SmallBusiness, new DateOnly(2026, 10, 8)).Should().BeNull();
            AvroConvert.LicenseNotice(AvroLicense.NonCommercial, new DateOnly(2026, 10, 8)).Should().BeNull();
        }

        [Test]
        public void Parse_WrongSigner_IsAcceptedButMarkedInvalid()
        {
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

            var license = AvroLicense.Parse(IssueKey(Payload, other), PublicKey);

            license.Licensee.Should().Be("Acme Ltd.");
            license.IsSignatureValid.Should().BeFalse();
            AvroConvert.LicenseNotice(license, new DateOnly(2026, 10, 8)).Should().Contain("could not be verified");
        }

        [Test]
        public void Parse_TamperedPayload_IsMarkedInvalid()
        {
            var key = IssueKey(Payload);
            var parts = key.Split('.');
            parts[1] = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(Payload.Replace("Acme Ltd.", "Evil Corp.")));

            var license = AvroLicense.Parse(string.Join('.', parts), PublicKey);

            license.Licensee.Should().Be("Evil Corp.");
            license.IsSignatureValid.Should().BeFalse();
        }

        [TestCase(" ")]
        [TestCase("Acme Ltd.")]
        [TestCase("AVC1.not-base64!.sig")]
        [TestCase("AVC2.eyJpZCI6IngifQ.AAAA")]
        public void Parse_Malformed_Throws(string value)
        {
            FluentActions.Invoking(() => AvroLicense.Parse(value, PublicKey)).Should().ThrowExactly<ArgumentException>();
        }

        [Test]
        public void Parse_PayloadWithoutLicensee_Throws()
        {
            FluentActions.Invoking(() => AvroLicense.Parse(IssueKey("""{"id":"AVC-2026-X"}"""), PublicKey)).Should().ThrowExactly<ArgumentException>();
        }

        [Test]
        public void Commercial_UsesEmbeddedPublicKey_RejectsForeignSignature()
        {
            var license = AvroLicense.Commercial(IssueKey(Payload));

            license.IsSignatureValid.Should().BeFalse();
        }

        [TestCase("NonCommercial", AvroLicenseKind.NonCommercial)]
        [TestCase(" smallbusiness ", AvroLicenseKind.SmallBusiness)]
        public void TryParse_FreeLicences(string value, AvroLicenseKind kind)
        {
            AvroLicense.TryParse(value).Kind.Should().Be(kind);
        }

        [TestCase("")]
        [TestCase("Commercial")]
        [TestCase("Commercial:Acme Ltd.")]
        [TestCase("Enterprise")]
        public void TryParse_InvalidValues_ReturnNull(string value)
        {
            AvroLicense.TryParse(value).Should().BeNull();
        }

        [Test]
        public void LicenseNotice_NoLicence_AsksForDeclaration()
        {
            AvroConvert.LicenseNotice(null, new DateOnly(2026, 10, 8)).Should().Contain("AvroConvert.License");
            AvroConvert.LicenseNotice(AvroLicense.SmallBusiness, new DateOnly(2026, 10, 8)).Should().BeNull();
        }

        [Test]
        public void LicenseNotice_SubscriptionEnded_OnlyForVersionsReleasedAfterwards()
        {
            var license = AvroLicense.Parse(IssueKey(Payload), PublicKey);

            AvroConvert.LicenseNotice(license, new DateOnly(2027, 10, 8)).Should().BeNull();
            AvroConvert.LicenseNotice(license, new DateOnly(2027, 10, 9)).Should().Contain("Renew");
        }

        [Test, NonParallelizable]
        public void EnsureLicenseNotice_NoLicence_WritesToStandardErrorOncePerProcess()
        {
            var previousLicense = AvroConvert.License;
            var previousError = Console.Error;
            var stderr = new System.IO.StringWriter();
            try
            {
                AvroConvert.License = null;
                Console.SetError(stderr);
                AvroConvert.ResetLicenseNoticeForTesting();

                AvroConvert.EnsureLicenseNotice();
                AvroConvert.EnsureLicenseNotice();

                var output = stderr.ToString();
                output.Should().StartWith("[AvroConvert] ").And.Contain("https://soltechnology.dev/avroconvert/");
                output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(1);
            }
            finally
            {
                Console.SetError(previousError);
                AvroConvert.License = previousLicense;
            }
        }

        [Test, NonParallelizable]
        public void EnsureLicenseNotice_DeclaredLicence_WritesNothing()
        {
            var previousLicense = AvroConvert.License;
            var previousError = Console.Error;
            var stderr = new System.IO.StringWriter();
            try
            {
                AvroConvert.License = AvroLicense.SmallBusiness;
                Console.SetError(stderr);
                AvroConvert.ResetLicenseNoticeForTesting();

                AvroConvert.EnsureLicenseNotice();

                stderr.ToString().Should().BeEmpty();
            }
            finally
            {
                Console.SetError(previousError);
                AvroConvert.License = previousLicense;
            }
        }


        [Test, NonParallelizable]
        public void EnsureLicenseNotice_ChecksOncePerProcess()
        {
            var previousLicense = AvroConvert.License;
            var previousError = Console.Error;
            var stderr = new System.IO.StringWriter();
            try
            {
                Console.SetError(stderr);
                AvroConvert.License = AvroLicense.SmallBusiness;
                AvroConvert.ResetLicenseNoticeForTesting();
                AvroConvert.EnsureLicenseNotice();

                AvroConvert.License = null;
                AvroConvert.EnsureLicenseNotice();

                stderr.ToString().Should().BeEmpty();
            }
            finally
            {
                Console.SetError(previousError);
                AvroConvert.License = previousLicense;
            }
        }

        private static string NoticeWrittenBy(AvroLicense license, Action act)
        {
            var previousLicense = AvroConvert.License;
            var previousError = Console.Error;
            var stderr = new System.IO.StringWriter();
            try
            {
                AvroConvert.License = license;
                Console.SetError(stderr);
                AvroConvert.ResetLicenseNoticeForTesting();

                act();

                return stderr.ToString();
            }
            finally
            {
                Console.SetError(previousError);
                AvroConvert.License = previousLicense;
            }
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_NoLicence_WritesNothing()
        {
            var output = NoticeWrittenBy(null, () =>
            {
                AvroLicense.NoticeHandledBy("datalake-iceberg");
                AvroLicense.NoticeHandledBy("another-product");
                AvroConvert.EnsureLicenseNotice();
            });

            output.Should().BeEmpty();
        }

        [TestCase("avroconvert", "avroconvert", true, "could not be verified")]
        [TestCase("avroconvert", "datalake-iceberg", false, "is for datalake-iceberg, not for AvroConvert")]
        [TestCase("2027-10-08", "2000-01-01", false, "Renew")]
        [NonParallelizable]
        public void NoticeHandledBy_DeclaredLicenceWithProblem_StillWritesNotice(string payloadValue, string replacement, bool foreignSigner, string notice)
        {
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var license = AvroLicense.Parse(IssueKey(Payload.Replace(payloadValue, replacement), foreignSigner ? other : null), PublicKey);

            var output = NoticeWrittenBy(license, () =>
            {
                AvroLicense.NoticeHandledBy("datalake-iceberg");
                AvroConvert.EnsureLicenseNotice();
            });

            output.Should().StartWith("[AvroConvert, bundled in datalake-iceberg] ").And.Contain(notice);
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_SeveralProducts_NamesTheFirstTrimmed()
        {
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var license = AvroLicense.Parse(IssueKey(Payload, other), PublicKey);

            var output = NoticeWrittenBy(license, () =>
            {
                AvroLicense.NoticeHandledBy("  datalake-iceberg ");
                AvroLicense.NoticeHandledBy("another-product");
                AvroConvert.EnsureLicenseNotice();
            });

            output.Should().StartWith("[AvroConvert, bundled in datalake-iceberg] ");
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_LicenceFromEnvironmentWithProblem_StillWritesNotice()
        {
            var previousVariable = Environment.GetEnvironmentVariable("AVROCONVERT_LICENSE");
            try
            {
                var output = NoticeWrittenBy(null, () =>
                {
                    // signed with the test key, so the embedded public key cannot verify it
                    Environment.SetEnvironmentVariable("AVROCONVERT_LICENSE", IssueKey(Payload));
                    AvroLicense.NoticeHandledBy("datalake-iceberg");
                    AvroConvert.EnsureLicenseNotice();
                });

                output.Should().Contain("could not be verified");
            }
            finally
            {
                Environment.SetEnvironmentVariable("AVROCONVERT_LICENSE", previousVariable);
            }
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_LicenceDeclaredAfterwards_DeclaredLicenceRulesApply()
        {
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

            var output = NoticeWrittenBy(null, () =>
            {
                AvroLicense.NoticeHandledBy("datalake-iceberg");
                AvroConvert.License = AvroLicense.Parse(IssueKey(Payload, other), PublicKey);
                AvroConvert.EnsureLicenseNotice();
            });

            output.Should().Contain("could not be verified");
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_ValidDeclaredLicence_WritesNothing()
        {
            var commercial = AvroLicense.Parse(IssueKey(Payload.Replace("2027-10-08", "2099-12-31")), PublicKey);

            foreach (var license in new[] { AvroLicense.NonCommercial, AvroLicense.SmallBusiness, commercial })
            {
                var output = NoticeWrittenBy(license, () =>
                {
                    AvroLicense.NoticeHandledBy("datalake-iceberg");
                    AvroConvert.EnsureLicenseNotice();
                });

                output.Should().BeEmpty();
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \t")]
        public void NoticeHandledBy_NullOrBlankProduct_Throws(string product)
        {
            FluentActions.Invoking(() => AvroLicense.NoticeHandledBy(product)).Should().ThrowExactly<ArgumentException>();
        }

        [Test, NonParallelizable]
        public void NoticeHandledBy_AfterNoticeWasShown_ChangesNothing()
        {
            var output = NoticeWrittenBy(null, () =>
            {
                AvroConvert.EnsureLicenseNotice();
                AvroLicense.NoticeHandledBy("datalake-iceberg");
                AvroConvert.EnsureLicenseNotice();
            });

            output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(1);
        }

        [Test, NonParallelizable]
        public void ResetLicenseNoticeForTesting_ClearsNoticeHandled()
        {
            var output = NoticeWrittenBy(null, () =>
            {
                AvroLicense.NoticeHandledBy("datalake-iceberg");
                AvroConvert.EnsureLicenseNotice();
                AvroConvert.ResetLicenseNoticeForTesting();
                AvroConvert.EnsureLicenseNotice();
            });

            output.Should().StartWith("[AvroConvert] ").And.Contain("AvroConvert.License");
        }

        [Test]
        public void Declaration_DoesNotAffectSerialization()
        {
            var previous = AvroConvert.License;
            try
            {
                AvroConvert.License = AvroLicense.Parse(IssueKey(Payload), PublicKey);
                var bytes = AvroConvert.Serialize(new { Name = "x", Value = 1 });
                bytes.Should().NotBeEmpty();
            }
            finally
            {
                AvroConvert.License = previous;
            }
        }
    }
}
