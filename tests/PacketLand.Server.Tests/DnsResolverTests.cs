using PacketLand.Core.Model;
using PacketLand.Server.Dns;
using Xunit;

namespace PacketLand.Server.Tests;

public class DnsResolverTests{
    private const int Tps = 10;

    [Fact]
    public void Known_domain_resolves_to_the_web_server(){
        var dns = new DnsResolver(Tps);

        Assert.Equal(Addresses.WebIp, dns.Resolve(Addresses.Domain, 0));
        Assert.Equal(1, dns.QueriesServed);
    }

    [Fact]
    public void Unknown_domain_has_no_answer(){
        Assert.Null(new DnsResolver(Tps).Resolve("nope.invalid", 0));
    }

    [Fact]
    public void Poisoned_entry_is_served_until_flushed(){
        var dns = new DnsResolver(Tps);
        dns.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);

        Assert.Equal(Addresses.AttackerIp, dns.Resolve(Addresses.Domain, 1));

        dns.Flush();

        Assert.Equal(Addresses.WebIp, dns.Resolve(Addresses.Domain, 2));
    }

    [Fact]
    public void Poisoned_entry_expires_with_its_ttl(){
        var dns = new DnsResolver(Tps);
        dns.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);

        var afterTtl = DnsResolver.CacheTtlSeconds * Tps;

        Assert.Equal(Addresses.WebIp, dns.Resolve(Addresses.Domain, afterTtl));
    }

    [Fact]
    public void Validation_makes_poisoning_much_harder(){
        var off = Successes(validation: false);
        var on = Successes(validation: true);

        Assert.InRange(off, 600, 800);
        Assert.InRange(on, 50, 150);

        static int Successes(bool validation){
            var dns = new DnsResolver(Tps) { ValidationEnabled = validation };
            var rng = new Random(123);
            var wins = 0;
            for (var i = 0; i < 1000; i++)
                if (dns.TryPoison(Addresses.Domain, Addresses.AttackerIp, rng, 0)) wins++;
            return wins;
        }
    }
}