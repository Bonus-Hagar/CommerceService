using System;
using System.Collections.Generic;
using NUnit.Framework;
using LSOmni.Common.Util;
using LSOmni.DataAccess.BOConnection.CentralPre.Dal;
using LSRetail.Omni.Domain.DataModel.Base;
using LSRetail.Omni.Domain.DataModel.Base.Replication;
using LSRetail.Omni.Domain.DataModel.Base.Retail;
using LSRetail.Omni.Domain.DataModel.Base.Setup;
using LSRetail.Omni.Domain.DataModel.Loyalty.Items;
using LSRetail.Omni.Domain.DataModel.Loyalty.Members;
using LSRetail.Omni.Domain.DataModel.Loyalty.Setup;

namespace UnitTests.LoySearch
{
    /// <summary>
    /// SQL injection tests, search text and store ids must be handled as values and never as SQL.
    ///
    /// SqlGuardRejectsQuoteButNotAtLevelOne runs without a database.
    /// The repository tests need a Central database, set the environment variable LSOMNI_TEST_BOSQL to
    /// the BOSql connection string (including NAVCompanyName) and optionally LSOMNI_TEST_LSCVERSION (default 22.0).
    /// They are reported as inconclusive when it is not set.
    /// </summary>
    [TestFixture]
    public class SearchTest
    {
        private BOConfiguration config;

        // store search splits the text on spaces, so these have no spaces to stay one search word
        private static readonly string[] StoreInjectionPayloads =
        {
            "'OR'1'='1",
            "x'OR1=1--",
            "';SELECT1;--",
            "%'OR[No_]LIKE'%"
        };

        private static readonly string[] InjectionPayloads =
        {
            "' OR '1'='1",
            "x' OR 1=1 --",
            "'; SELECT 1; --",
            "%' OR [No_] LIKE '%"
        };

        private void RequireDatabase()
        {
            string bosql = Environment.GetEnvironmentVariable("LSOMNI_TEST_BOSQL");
            if (string.IsNullOrWhiteSpace(bosql))
                Assert.Inconclusive("Set LSOMNI_TEST_BOSQL to a Central database connection string to run this test");

            config = new BOConfiguration();
            config.Settings.Add(new TenantSetting(ConfigKey.BOSql.ToString(), bosql, string.Empty, "string", false, false));
        }

        private static void NoThrow(Action code, string message = "")
        {
            Assert.DoesNotThrow(() => code(), message);
        }

        private static void ThrowsUnauthorized(Action code)
        {
            Assert.Throws<UnauthorizedAccessException>(() => code());
        }

        private static Version CentralVersion()
        {
            string ver = Environment.GetEnvironmentVariable("LSOMNI_TEST_LSCVERSION");
            return new Version(string.IsNullOrWhiteSpace(ver) ? "22.0" : ver);
        }

        [Test]
        public void CustomerSearchInjectionReturnsNothing(
            [Values(CustomerSearchType.CustomerId, CustomerSearchType.Email, CustomerSearchType.Name, CustomerSearchType.PhoneNumber)] CustomerSearchType type)
        {
            RequireDatabase();
            CustomerRepository rep = new CustomerRepository(config);
            foreach (string payload in InjectionPayloads)
            {
                List<Customer> actual = null;
                NoThrow(() => actual = rep.CustomerSearch(type, payload, 10), "Search type " + type + " payload " + payload);
                Assert.That(actual, Is.Empty, "Search type " + type + " payload " + payload);
            }
        }

        [Test]
        public void CustomerSearchWithApostropheWorks()
        {
            RequireDatabase();
            CustomerRepository rep = new CustomerRepository(config);
            NoThrow(() => rep.CustomerSearch(CustomerSearchType.Name, "O'Brien", 10));
        }

        [Test]
        public void CustomerSearchStillFindsCustomers()
        {
            RequireDatabase();
            CustomerRepository rep = new CustomerRepository(config);
            Assert.That(rep.CustomerSearch(CustomerSearchType.CustomerId, "1", 10), Is.Not.Empty);
            Assert.That(rep.CustomerSearch(CustomerSearchType.Name, "****", 10), Is.Not.Empty);
        }

        [Test]
        public void StoreLoySearchInjectionReturnsNothing()
        {
            RequireDatabase();
            StoreRepository rep = new StoreRepository(config, CentralVersion());
            foreach (string payload in StoreInjectionPayloads)
            {
                List<Store> actual = null;
                NoThrow(() => actual = rep.StoreLoySearch(payload), "Payload " + payload);
                Assert.That(actual, Is.Empty, "Payload " + payload);
            }
        }

        [Test]
        public void StoreLoySearchStillFindsStores()
        {
            RequireDatabase();
            StoreRepository rep = new StoreRepository(config, CentralVersion());
            Assert.That(rep.StoreLoySearch("Cron"), Is.Not.Empty);
        }

        [Test]
        public void ItemsPageSearchInjectionReturnsNothing()
        {
            RequireDatabase();
            ItemRepository rep = new ItemRepository(config, CentralVersion());
            foreach (string payload in InjectionPayloads)
            {
                List<LoyItem> actual = null;
                NoThrow(() => actual = rep.ItemsPage(10, 1, "", "", payload, "", false, new Statistics()), "Payload " + payload);
                Assert.That(actual, Is.Empty, "Payload " + payload);
            }
        }

        [Test]
        public void ItemLoySearchInjectionReturnsNothing()
        {
            RequireDatabase();
            ItemRepository rep = new ItemRepository(config, CentralVersion());
            foreach (string payload in InjectionPayloads)
            {
                List<LoyItem> actual = null;
                NoThrow(() => actual = rep.ItemLoySearch(payload, "", 10, false, new Statistics()), "Payload " + payload);
                Assert.That(actual, Is.Empty, "Payload " + payload);
            }
        }

        [Test]
        public void ItemLoySearchStoreIdInjectionIsTreatedAsValue()
        {
            RequireDatabase();

            // the store id is bound as a parameter, a quote in it must not widen the result
            ItemRepository rep = new ItemRepository(config, CentralVersion());
            List<LoyItem> actual = null;
            NoThrow(() => actual = rep.ItemLoySearch("a", "S0001' OR '1'='1", 10, false, new Statistics()));
            Assert.That(actual, Is.Empty);
        }

        [Test]
        public void StoreIdInjectionIsTreatedAsValue()
        {
            RequireDatabase();

            // the store id is used as an SQL parameter, a quote in it must not change the query result
            string storeId = "S0001' OR '1'='1";
            string lastKey = "0";
            string maxKey = "0";
            int remaining = 0;

            HierarchyRepository rep = new HierarchyRepository(config);
            List<ReplHierarchy> actual = null;
            NoThrow(() => actual = rep.ReplicateHierarchy(storeId, 100, true, ref lastKey, ref maxKey, ref remaining));
            Assert.That(actual, Is.Empty);
        }

        [Test]
        public void SqlGuardRejectsQuoteButNotAtLevelOne()
        {
            ThrowsUnauthorized(() => SQLHelper.CheckForSQLInjection("x' OR '1'='1"));
            NoThrow(() => SQLHelper.CheckForSQLInjection("[Code]='A'", 1));
            Assert.That(SQLHelper.CheckForSQLInjection("S0001"), Is.EqualTo("S0001"));
        }
    }
}
