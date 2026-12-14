using System.Text;
using XamppControl.Core;

namespace XamppControl.Sites;

/// <summary>
/// Writes nginx.conf for the nginx the panel installs beside Apache: localhost on htdocs with phpMyAdmin, and
/// one server per site from the Sites tool. The panel owns the file and rewrites it on every start, so the
/// sites follow the Sites tool; what is added by hand goes into conf\custom\*.conf, which the file includes.
/// PHP is answered by php-cgi.exe on a local port, the default PHP's or the one a site names.
/// </summary>
public static class NginxConfig
{
    /// <summary>The folder with the user's own additions, relative to nginx's conf folder.</summary>
    public const string CustomFolder = "custom";

    /// <summary>Full path of nginx.conf.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The path under root\nginx\conf.</returns>
    public static string ConfigPath(string root) => Path.Combine(root, "nginx", "conf", "nginx.conf");

    /// <summary>Builds the whole nginx.conf.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="sites">The sites from the Sites tool.</param>
    /// <param name="httpPort">The HTTP port, the one Apache uses.</param>
    /// <param name="httpsPort">The HTTPS port, the one Apache uses.</param>
    /// <param name="defaultPhpPort">The port of the default PHP's php-cgi.exe.</param>
    /// <param name="certificate">
    /// The certificate and key files for HTTPS, the ones Apache uses; null serves everything over HTTP only.
    /// </param>
    /// <returns>The file's text, with Windows line endings.</returns>
    public static string Build(
        string root,
        IReadOnlyList<Site> sites,
        int httpPort,
        int httpsPort,
        int defaultPhpPort,
        (string Certificate, string Key)? certificate)
    {
        var text = new StringBuilder();
        Line(text, "# Written by Modern XAMPP Control Panel on every start of nginx; changes made here are lost.");
        Line(text, $"# Put your own server blocks and settings in conf\\{CustomFolder}\\*.conf instead.");
        Line(text, "");
        Line(text, "worker_processes 1;");
        Line(text, "error_log logs/error.log;");
        Line(text, "pid logs/nginx.pid;");
        Line(text, "");
        Line(text, "events {");
        Line(text, "    worker_connections 1024;");
        Line(text, "}");
        Line(text, "");
        Line(text, "http {");
        Line(text, "    include mime.types;");
        Line(text, "    default_type application/octet-stream;");
        Line(text, "    access_log logs/access.log;");
        Line(text, "    sendfile on;");
        Line(text, "    keepalive_timeout 65;");
        Line(text, "    client_max_body_size 256m;");
        Line(text, "    fastcgi_read_timeout 300;");
        Line(text, "    server_names_hash_bucket_size 128;");
        Line(text, "    index index.php index.html index.htm;");
        if (certificate is { } files)
        {
            Line(text, $"    ssl_certificate \"{Forward(files.Certificate)}\";");
            Line(text, $"    ssl_certificate_key \"{Forward(files.Key)}\";");
        }
        Line(text, "");

        bool hasHttps = certificate is not null;
        AppendLocalhost(text, root, httpPort, hasHttps ? httpsPort : null, defaultPhpPort);
        foreach (Site site in sites)
        {
            int phpPort = site.Php.Trim().Length > 0 ? Php.SitePhp.Port(site.Php) : defaultPhpPort;
            AppendServer(
                text, site.Host, site.Folder, httpPort, hasHttps && site.UseHttps ? httpsPort : null, phpPort);
        }

        Line(text, $"    include {CustomFolder}/*.conf;");
        Line(text, "}");
        return text.ToString();
    }

    /// <summary>localhost: htdocs, and phpMyAdmin where XAMPP's Apache has it.</summary>
    private static void AppendLocalhost(StringBuilder text, string root, int httpPort, int? httpsPort, int phpPort)
    {
        Line(text, "    server {");
        Line(text, $"        listen {httpPort} default_server;");
        if (httpsPort is { } https)
        {
            Line(text, $"        listen {https} ssl default_server;");
        }
        Line(text, "        server_name localhost;");
        Line(text, $"        root \"{Forward(Path.Combine(root, "htdocs"))}\";");
        Line(text, "");
        Line(text, "        location = /phpmyadmin {");
        Line(text, "            return 301 /phpmyadmin/;");
        Line(text, "        }");
        Line(text, "        location ^~ /phpmyadmin/ {");
        Line(text, $"            alias \"{Forward(Path.Combine(root, "phpMyAdmin"))}/\";");
        Line(text, "            location ~ \\.php$ {");
        Line(text, $"                fastcgi_pass 127.0.0.1:{phpPort};");
        Line(text, "                include fastcgi_params;");
        Line(text, "                fastcgi_param SCRIPT_FILENAME $request_filename;");
        Line(text, "            }");
        Line(text, "        }");
        AppendPhp(text, phpPort);
        Line(text, "    }");
        Line(text, "");
    }

    private static void AppendServer(
        StringBuilder text,
        string host,
        string folder,
        int httpPort,
        int? httpsPort,
        int phpPort)
    {
        Line(text, "    server {");
        Line(text, $"        listen {httpPort};");
        if (httpsPort is { } https)
        {
            Line(text, $"        listen {https} ssl;");
        }
        Line(text, $"        server_name {host};");
        Line(text, $"        root \"{Forward(folder)}\";");
        Line(text, "");
        AppendPhp(text, phpPort);
        Line(text, "    }");
        Line(text, "");
    }

    /// <summary>
    /// What every server shares: addresses without a file go to index.php, as WordPress, Joomla, Drupal and
    /// Laravel expect; .php files go to php-cgi.exe; and .htaccess files, which nginx does not read, stay hidden.
    /// </summary>
    private static void AppendPhp(StringBuilder text, int phpPort)
    {
        Line(text, "        location / {");
        Line(text, "            try_files $uri $uri/ /index.php?$args;");
        Line(text, "        }");
        Line(text, "        location ~ [^/]\\.php(/|$) {");
        Line(text, "            fastcgi_split_path_info ^(.+?\\.php)(/.*)$;");
        Line(text, "            if (!-f $document_root$fastcgi_script_name) {");
        Line(text, "                return 404;");
        Line(text, "            }");
        Line(text, $"            fastcgi_pass 127.0.0.1:{phpPort};");
        Line(text, "            fastcgi_index index.php;");
        Line(text, "            include fastcgi_params;");
        Line(text, "            fastcgi_param SCRIPT_FILENAME $document_root$fastcgi_script_name;");
        Line(text, "            fastcgi_param PATH_INFO $fastcgi_path_info;");
        Line(text, "        }");
        Line(text, "        location ~ /\\.ht {");
        Line(text, "            deny all;");
        Line(text, "        }");
    }

    /// <summary>nginx wants forward slashes, also on Windows.</summary>
    private static string Forward(string path) => path.Replace('\\', '/').TrimEnd('/');

    private static void Line(StringBuilder text, string line) => text.Append(line).Append("\r\n");
}
