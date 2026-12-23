//! Finding and recognising Athenaeum servers. Everything here blocks: call it from a background thread.
//! The same rules as the Android app (apps/android, Servers.kt).

use serde::{Deserialize, Serialize};
use std::collections::HashSet;
use std::net::{IpAddr, Ipv4Addr, SocketAddr, TcpStream};
use std::sync::{mpsc, Arc, Mutex};
use std::time::Duration;
use ureq::tls::{RootCerts, TlsConfig};
use url::Url;

const PORT: u16 = 8100;

/// `url` always ends with "/" (and keeps a Base URL such as "/srv/").
#[derive(Clone, Debug, Serialize, Deserialize, PartialEq)]
pub struct Server {
    pub url: String,
    pub name: String,
}

/// What went wrong, in the codes of the "which server?" page.
pub type Problem = &'static str;

/// A machine at home: tried on the usual port, and without https first.
fn is_local(host: &str) -> bool {
    let h = host.to_lowercase();
    h == "localhost" || !h.contains('.') || h.starts_with('[') || h.parse::<Ipv4Addr>().is_ok() || [".local", ".lan", ".home", ".internal"].iter().any(|e| h.ends_with(e))
}

/// What the person typed, as the addresses it can mean, most likely first.
pub fn candidates(typed: &str) -> Result<Vec<String>, Problem> {
    let text = typed.trim().trim_end_matches('/');
    if text.is_empty() || text.ends_with(':') || text.chars().any(char::is_whitespace) {
        return Err("invalid");
    }
    let lower = text.to_lowercase();
    let (scheme, rest) = if lower.starts_with("https://") {
        (Some("https"), &text[8..])
    } else if lower.starts_with("http://") {
        (Some("http"), &text[7..])
    } else if text.contains("://") {
        return Err("invalid");
    } else {
        (None, text)
    };
    let end = rest.find(['/', '?', '#']).unwrap_or(rest.len());
    let authority = &rest[..end];
    let path = rest[end..].split(['?', '#']).next().unwrap_or("").trim_end_matches('/');
    let port = authority.rfind(':').filter(|i| !authority[i + 1..].is_empty() && authority[i + 1..].chars().all(|c| c.is_ascii_digit()));
    let host = port.map_or(authority, |i| &authority[..i]);
    if host.is_empty() || host.contains('@') {
        return Err("invalid");
    }
    let local = is_local(host);
    let roots = match (scheme, port.is_some()) {
        (Some("http"), false) if local => vec![format!("http://{host}"), format!("http://{host}:{PORT}")],
        (Some(s), _) => vec![format!("{s}://{authority}")],
        (None, true) if local => vec![format!("http://{authority}"), format!("https://{authority}")],
        (None, true) => vec![format!("https://{authority}"), format!("http://{authority}")],
        (None, false) if local => vec![format!("http://{host}:{PORT}"), format!("http://{host}"), format!("https://{host}")],
        (None, false) => vec![format!("https://{host}"), format!("http://{host}"), format!("http://{host}:{PORT}")],
    };
    // A page copied from the browser (".../library/3") is fine: the server is at one of the folders above.
    let mut folders = vec![path];
    while let Some(i) = folders.last().and_then(|f| f.rfind('/')) {
        folders.push(&path[..i]);
    }
    Ok(roots.iter().flat_map(|r| folders.iter().map(move |f| format!("{r}{f}/"))).collect())
}

fn agent(timeout: u64) -> ureq::Agent {
    ureq::Agent::config_builder()
        .timeout_global(Some(Duration::from_secs(timeout)))
        // Certificates trusted by Windows or Linux, so one installed by the owner works here too.
        .tls_config(TlsConfig::builder().root_certs(RootCerts::PlatformVerifier).build())
        .max_redirects(5)
        .http_status_as_error(false)
        .user_agent(concat!("AthenaeumDesktop/", env!("CARGO_PKG_VERSION")))
        .build()
        .into()
}

/// The JSON at an address, and where redirects led.
fn get(agent: &ureq::Agent, url: &str) -> Result<(serde_json::Value, String), Problem> {
    use ureq::ResponseExt;
    let mut r = agent.get(url).header("Accept", "application/json").call().map_err(|e| match e {
        ureq::Error::Timeout(_) => "timeout",
        ureq::Error::Tls(_) | ureq::Error::Rustls(_) => "tls",
        ureq::Error::BadUri(_) | ureq::Error::Http(_) => "invalid",
        ureq::Error::Io(ref io) if io.to_string().contains("certificate") => "tls",
        ureq::Error::TooManyRedirects | ureq::Error::RedirectFailed => "notathenaeum",
        _ => "unreachable",
    })?;
    // The address answers but the server behind it does not (a proxy whose server is stopped).
    let code = r.status().as_u16();
    if (502..=504).contains(&code) || (520..=530).contains(&code) {
        return Err("unreachable");
    }
    if code != 200 {
        return Err("notathenaeum");
    }
    let end = r.get_uri().to_string();
    let text = r.body_mut().with_config().limit(256 * 1024).read_to_string().map_err(|_| "notathenaeum")?;
    Ok((serde_json::from_str(&text).map_err(|_| "notathenaeum")?, end))
}

fn ask(url: &str, timeout: u64) -> Result<Server, Problem> {
    let agent = agent(timeout);
    let (health, end) = get(&agent, &format!("{url}api/health"))?;
    if health["name"] != "Athenaeum Server" {
        return Err("notathenaeum");
    }
    // Redirected (http to https): keep where it led.
    let base = end.strip_suffix("api/health").ok_or("notathenaeum")?.to_string();
    let name = get(&agent, &format!("{base}api/auth/state")).ok().and_then(|(s, _)| s["siteName"].as_str().map(str::to_string)).filter(|n| !n.trim().is_empty());
    Ok(Server { url: base, name: name.unwrap_or_else(|| "Athenaeum".into()) })
}

/// The server behind an address.
pub fn check(typed: &str) -> Result<Server, Problem> {
    let rank = |c: Problem| ["invalid", "unreachable", "timeout", "tls", "notathenaeum"].iter().position(|x| *x == c).unwrap_or(0);
    let mut worst = "unreachable";
    let mut dead = HashSet::new();
    for url in candidates(typed)? {
        let origin = url.split('/').take(3).collect::<Vec<_>>().join("/");
        if dead.contains(&origin) {
            continue;
        }
        match ask(&url, 8) {
            Ok(s) => return Ok(s),
            Err(code) => {
                if matches!(code, "unreachable" | "timeout" | "tls") {
                    dead.insert(origin);
                }
                // The most telling answer wins: a wrong site, then a bad certificate, then a slow one.
                if rank(code) > rank(worst) {
                    worst = code;
                }
            }
        }
    }
    Err(worst)
}

/// Host of the sign-in portal of this server, if it has one.
pub fn portal_host(url: &str) -> Option<String> {
    let (state, _) = get(&agent(8), &format!("{url}api/auth/state")).ok()?;
    Url::parse(state["portal"]["url"].as_str()?).ok()?.host_str().map(str::to_string)
}

/// Servers of the local network on the usual port: every address of the /24 around this computer is tried.
pub fn scan() -> Vec<Server> {
    let mut nets: Vec<[u8; 3]> = if_addrs::get_if_addrs().unwrap_or_default().into_iter()
        .filter_map(|i| match i.ip() { IpAddr::V4(a) if a.is_private() => { let o = a.octets(); Some([o[0], o[1], o[2]]) } _ => None }).collect();
    nets.sort();
    nets.dedup();
    let mut ips: Vec<Ipv4Addr> = nets.iter().take(4).flat_map(|n| (1..=254).map(move |l| Ipv4Addr::new(n[0], n[1], n[2], l))).collect();
    // A server on this very computer that only listens to itself.
    ips.push(Ipv4Addr::LOCALHOST);
    let todo = Arc::new(Mutex::new(ips));
    let (tx, rx) = mpsc::channel();
    for _ in 0..64 {
        let (todo, tx) = (todo.clone(), tx.clone());
        std::thread::spawn(move || loop {
            let Some(ip) = todo.lock().unwrap().pop() else { break };
            if TcpStream::connect_timeout(&SocketAddr::from((ip, PORT)), Duration::from_millis(600)).is_ok() {
                if let Ok(s) = ask(&format!("http://{ip}:{PORT}/"), 3) {
                    let _ = tx.send(s);
                }
            }
        });
    }
    drop(tx);
    let mut found: Vec<Server> = rx.iter().collect();
    // This computer's own address was found on the network too: once is enough.
    if found.len() > 1 {
        let here: Vec<String> = if_addrs::get_if_addrs().unwrap_or_default().iter().map(|i| format!("http://{}:{PORT}/", i.ip())).collect();
        if found.iter().any(|s| !s.url.contains("127.0.0.1") && here.contains(&s.url)) {
            found.retain(|s| !s.url.contains("127.0.0.1"));
        }
    }
    found.sort_by(|a, b| a.url.cmp(&b.url));
    found
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn addresses() {
        let c = |s| candidates(s).unwrap();
        assert_eq!(c("192.168.0.10"), ["http://192.168.0.10:8100/", "http://192.168.0.10/", "https://192.168.0.10/"]);
        assert_eq!(c(" 192.168.0.10:8100/ "), ["http://192.168.0.10:8100/", "https://192.168.0.10:8100/"]);
        assert_eq!(c("books.example.com"), ["https://books.example.com/", "http://books.example.com/", "http://books.example.com:8100/"]);
        assert_eq!(c("https://books.example.com/srv/library/3?x=1"), ["https://books.example.com/srv/library/3/", "https://books.example.com/srv/library/", "https://books.example.com/srv/", "https://books.example.com/"]);
        assert_eq!(c("http://nas"), ["http://nas/", "http://nas:8100/"]);
        for bad in ["", "   ", "ftp://x", "two words", "https://", "me@host"] { assert!(candidates(bad).is_err(), "{bad}"); }
    }
}
