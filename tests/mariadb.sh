#!/usr/bin/env bash
# Recette locale sur Ubuntu avec une base jetable, hors de toute instance existante.
set -euo pipefail
umask 077
test "$(id -u)" -ne 0 || { echo "Utilisez un compte ordinaire."; exit 1; }
src=$(realpath "${1:?Indiquez le dossier contenant Mike.dll}")
test -f "$src/Mike.dll"
dotnet=$(command -v dotnet)
T=$(mktemp -d /tmp/mike-acceptance-XXXXXXXX)
server=""
web=""
finish(){
 if [ -n "$web" ]; then kill "$web" 2>/dev/null || true; wait "$web" || true; fi
 if [ -n "$server" ]; then kill -TERM "$server" 2>/dev/null || true; wait "$server" || true; fi
 cd /tmp
 if [[ "$T" =~ ^/tmp/mike-acceptance-[a-zA-Z0-9]{8}$ ]] && [ "$(realpath "$T")" = "$T" ]; then
   rm -rf -- "$T"
 fi
}
trap finish EXIT
cd "$T"
cp "$src"/Mike.{dll,deps.json,runtimeconfig.json} .
export HOME="$T"
exe=("$dotnet" "$T/Mike.dll")
"${exe[@]}" --test
sock="$T/m.sock"
admin=(mariadb --no-defaults --protocol=SOCKET --socket="$sock" --user="$(id -un)" -NB)
mariadb-install-db --no-defaults --auth-root-authentication-method=socket --auth-root-socket-user="$(id -un)" --datadir="$T/data" --skip-test-db > install.log
mariadbd --no-defaults --datadir="$T/data" --skip-networking --socket="$sock" --pid-file="$T/server.pid" --log-error="$T/error.log" --innodb-buffer-pool-size=32M --max-connections=10 &
server=$!
for i in {1..60}; do if "${admin[@]}" -e 'SELECT 1' >/dev/null 2>&1; then break; fi; sleep .25; done
"${admin[@]}" -e 'SELECT VERSION(),@@skip_networking; CREATE DATABASE mike; CREATE DATABASE restored;'
for role in schema ingest reader; do
  pw=$(openssl rand -hex 18)
  printf '[client]\nprotocol=SOCKET\nsocket=%s\nuser=%s\npassword=%s\ndatabase=mike\n' "$sock" "$role" "$pw" > "$role.cnf"
  printf "CREATE USER '%s'@'localhost' IDENTIFIED BY '%s';\n" "$role" "$pw" | "${admin[@]}"
done
unset pw
"${admin[@]}" <<'SQL'
GRANT CREATE ON mike.* TO 'schema'@'localhost';
SQL
runmike(){ role=$1; shift; "${exe[@]}" --maria-client /usr/bin/mariadb --database-file "$T/$role.cnf" "$@"; }
runmike schema --init-db
"${admin[@]}" <<'SQL'
GRANT INSERT ON mike.mike_reports TO 'ingest'@'localhost';
GRANT SELECT ON mike.mike_reports TO 'reader'@'localhost';
SQL
echo '{"Node":"poste-a","Epoch":1760000000,"Tasks":20,"Running":3,"Check":2,"AlertTasks":4}' > one.json
echo '{"Node":"poste-b","Epoch":1760000001,"Tasks":10,"Running":0,"Check":1,"AlertTasks":null}' > two.json
runmike ingest --import one.json
sed 's/"AlertTasks":4/"AlertTasks":5/' one.json > duplicate.json
runmike ingest --import duplicate.json
runmike ingest --import two.json
echo '{"Node":"absent","Epoch":1760000000}' > invalid.json
if runmike ingest --import invalid.json 2>/dev/null; then exit 30; fi
if runmike reader --import one.json 2>/dev/null; then exit 31; fi
if mariadb --defaults-file="$T/ingest.cnf" -e 'select * from mike_reports' 2>/dev/null; then exit 32; fi
if mariadb --defaults-file="$T/ingest.cnf" -e 'UPDATE mike_reports SET tasks=0' 2>/dev/null; then exit 33; fi
echo 'Séparation des droits vérifiée'
"${exe[@]}" --maria-client /usr/bin/mariadb --database-file "$T/reader.cnf" --reports-only --no-browser > web.log 2>&1 &
web=$!
uri=http://127.0.0.1:51249
for i in {1..50}; do if curl -q --noproxy '*' -fs "$uri/" >/dev/null; then break; fi; sleep .25; done
kill -0 "$web"
curl -q --noproxy '*' -fsS -H 'X-Mike: local' "$uri/reports" > reports.json
python3 -I - <<'PY'
import json
rows=json.load(open('reports.json'))
assert len(rows)==2 and rows[0]['node']=='poste-b' and rows[0]['alertTasks'] is None and rows[1]['alertTasks']==4
print('Lecture HTTP, ordre, doublon, donnée absente vérifiés')
PY
for path in reports tasks catalog; do
 expected=404; if [ "$path" = reports ]; then expected=403; fi
 test "$(curl -q --noproxy '*' -so /dev/null -w '%{http_code}' "$uri/$path")" = "$expected"
done
kill "$web"; wait "$web"; web=""
mariadb-dump --no-defaults --protocol=SOCKET --socket="$sock" --user="$(id -un)" --single-transaction mike mike_reports > backup.sql
"${admin[@]}" restored < backup.sql
for db in mike restored; do "${admin[@]}" "$db" -e 'SELECT * FROM mike_reports ORDER BY node,epoch' > "$db.tsv"; done
cmp mike.tsv restored.tsv
test "$(wc -l < restored.tsv)" -eq 2
echo 'Sauvegarde et restauration comparées : 2/2. Serveur web arrêté.'
kill -TERM "$server"; wait "$server"; server=""
test ! -S "$sock"
echo "Recette isolée terminée"
