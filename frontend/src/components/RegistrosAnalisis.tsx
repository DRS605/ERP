import { useEffect, useState } from "react";
import { consultaPara, escribir, escribirCifra, type Datos, type Diseno, type Filtro, type Registros } from "../lib/analisis";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Enlace } from "./Enlace";
import { Modal } from "./Modal";

interface Props { titulo: string; diseno: Diseno; datos: Datos; filtros: Filtro[]; onCerrar: () => void }

/** Los registros que forman una cifra, del más reciente al más antiguo, con su documento. */
export function RegistrosAnalisis({ titulo, diseno, datos, filtros, onCerrar }: Props) {
  const toast = useToast();
  const [leidos, setLeidos] = useState<Registros | null>(null);
  const [error, setError] = useState("");
  const base = consultaPara(diseno, datos);
  const consulta = { ...base, filtros: [...base.filtros, ...filtros] };
  useEffect(() => {
    api.post<Registros>("/informes/analisis/registros", consulta).then(setLeidos).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  const exportar = () => descargarListado("/informes/analisis/registros/excel", `registros-${hoyIso().replace(/-/g, "")}.xlsx`, { consulta, titulo: `Registros ${titulo}` }).catch((e: Error) => toast(e.message, "err"));

  return (
    <Modal titulo={titulo} onCerrar={onCerrar} ancho={1180} conEscape>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!leidos && !error && <p className="muted" role="status">Cargando…</p>}
      {leidos && (
        <>
          <div className="mando-tabla">
            <span>{leidos.registros > leidos.filas.length ? `${leidos.filas.length} de ${escribir(leidos.registros, "Entero")} registros` : leidos.registros === 1 ? "1 registro" : `${leidos.registros} registros`}</span>
            {sesion.tienePermiso("datos.exportar") && leidos.registros > 0 && <button type="button" className="btn small secondary" onClick={() => void exportar()}>Excel</button>}
          </div>
          {leidos.registros > 0 && (
            <div className="tabla-desplazable tabla-registros">
              <table className="tabla-analisis" aria-label="Registros">
                <thead><tr>{leidos.columnas.map((c) => <th key={c.clave} className={cifra(c.formato) ? "num" : undefined}>{c.nombre}</th>)}</tr></thead>
                <tbody>
                  {leidos.filas.map((f, i) => (
                    <tr key={i}>
                      {f.celdas.map((v, n) => {
                        const { clave, formato } = leidos.columnas[n];
                        return <td key={clave} className={cifra(formato) ? "num" : formato === "Texto" && n > 0 ? "texto" : undefined}>{n === 0 && f.documentoId ? <Enlace a={`/${leidos.documento}/${f.documentoId}`} className="mono entero">{String(v ?? "")}</Enlace> : escribirCifra(v, formato)}</td>;
                      })}
                    </tr>
                  ))}
                </tbody>
                <tfoot><tr>{leidos.columnas.map((c, n) => <td key={c.clave} className={cifra(c.formato) ? "num" : undefined}>{n === 0 ? "Total" : escribir(leidos.totales[n], c.formato).replace(/\s€$/, "")}</td>)}</tr></tfoot>
              </table>
            </div>
          )}
        </>
      )}
    </Modal>
  );
}

const cifra = (formato: string) => formato !== "Texto" && formato !== "Fecha";
