namespace SimpleFtp.Services;

sealed class ServerFactory(ActivityHub hub) : IServerFactory
{
    public IFileServer CreateFtp(string root, string user, string pass, int port) => new FtpServer(root, user, pass, port, hub);
    public IFileServer CreateSftp(string root, string user, string pass, int port) => new SftpServer(root, user, pass, port, hub);
}
