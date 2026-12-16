using PacketLand.ClientCore;
using Xunit;

namespace PacketLand.ClientCore.Tests;

public class ConnectionOptionsTests{
    [Fact]
    public void Defaults_are_loopback_and_5000(){
        var options = ConnectionOptions.Parse(Array.Empty<string>());

        Assert.Equal("127.0.0.1", options.Host);
        Assert.Equal(5000, options.Port);
        Assert.Equal("127.0.0.1:5000", options.Endpoint);
    }

    [Fact]
    public void Host_and_port_are_read(){
        var options = ConnectionOptions.Parse(new[] { "--host", "192.168.1.20", "--port", "6000" });

        Assert.Equal("192.168.1.20", options.Host);
        Assert.Equal(6000, options.Port);
        Assert.Equal("192.168.1.20:6000", options.Endpoint);
    }

    [Fact]
    public void Equals_syntax_is_accepted(){
        var options = ConnectionOptions.Parse(new[] { "--host=10.0.0.9", "--port=5055" });

        Assert.Equal("10.0.0.9", options.Host);
        Assert.Equal(5055, options.Port);
    }

    [Fact]
    public void Flag_names_are_not_case_sensitive(){
        var options = ConnectionOptions.Parse(new[] { "--HOST", "10.0.0.9", "--Port", "5055" });

        Assert.Equal("10.0.0.9", options.Host);
        Assert.Equal(5055, options.Port);
    }

    [Fact]
    public void Other_flags_are_ignored(){
        var options = ConnectionOptions.Parse(
            new[] { "--roles", "Client,Router", "--use-fixtures", "--host", "10.0.0.5" });

        Assert.Equal("10.0.0.5", options.Host);
        Assert.Equal(5000, options.Port);
    }

    [Theory]
    [InlineData("--host")]
    [InlineData("--port")]
    public void A_flag_without_a_value_is_rejected(string flag){
        Assert.Throws<ArgumentException>(() => ConnectionOptions.Parse(new[] { flag }));
    }

    [Fact]
    public void A_flag_followed_by_another_flag_is_rejected(){
        Assert.Throws<ArgumentException>(() => ConnectionOptions.Parse(new[] { "--host", "--port", "5000" }));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("5000x")]
    [InlineData("")]
    public void Bad_ports_are_rejected(string port){
        Assert.Throws<ArgumentException>(() => ConnectionOptions.Parse(new[] { "--port", port }));
    }

    [Fact]
    public void Empty_host_is_rejected(){
        Assert.Throws<ArgumentException>(() => ConnectionOptions.Parse(new[] { "--host=" }));
    }
}