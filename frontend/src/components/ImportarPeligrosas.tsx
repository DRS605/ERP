import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import { nombrePeligrosa, type ImportacionPeligrosas } from "../lib/peligrosas";
import { CampoFichero, leerBase64 } from "./LecturaTarifa";
import { Modal } from "./Modal";

interface Props {
  onCerrar: () => void;
  onImportadas: (mensaje: string) => void;
}

/** «1 mercancía», «23 mercancías». */
const mercancias = (n: number) => (n === 1 ? "1 mercancía" : `${cantidad(n)} mercancías`);

/** Pone al día las mercancías peligrosas con la lista del ADR, que cambia cada dos años. Enseña antes qué cambia. */
export function ImportarPeligrosas({ onCerrar, onImportadas }: Props) {
  const [fichero, setFichero] = useState<{ contenido: string; version: number } | null>(null);
  const [anadirNuevas, setAnadirNuevas] = useState(true);
  const [listaCompleta, setListaCompleta] = useState(false);
  const [previa, setPrevia] = useState<ImportacionPeligrosas | null>(null);
  const [leyendo, setLeyendo] = useState(false);
  const [error, setError] = useState("");

  const leer = (previsualizar: boolean) =>
    api.post<ImportacionPeligrosas>("/mercancias-peligrosas/importar", { contenidoBase64: fichero?.contenido ?? null, anadirNuevas, listaCompleta, previsualizar });

  useEffect(() => {
    if (!fichero) return;
    let vivo = true;
    setLeyendo(true);
    setError("");
    leer(true)
      .then((r) => vivo && setPrevia(r ?? null))
      .catch((e: Error) => {
        if (!vivo) return;
        setPrevia(null);
        setError(e.message || "No se pudo leer el fichero.");
      })
      .finally(() => vivo && setLeyendo(false));
    return () => {
      vivo = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [fichero?.version, anadirNuevas, listaCompleta]);

  async function elegir(f: File | undefined) {
    if (!f) return;
    try {
      const contenido = await leerBase64(f);
      setPrevia(null);
      setFichero((antes) => ({ contenido, version: (antes?.version ?? 0) + 1 }));
    } catch (e) {
      setError((e as Error).message);
    }
  }

  const cambia = previa ? previa.nuevas + previa.cambian + previa.deBaja : 0;
  async function importar() {
    if (!fichero) throw new Error("Selecciona el fichero.");
    if (leyendo || !previa) throw new Error(error || "Espera a que se lea el fichero.");
    if (cambia === 0) throw new Error("El fichero no cambia ninguna mercancía.");
    const r = await leer(false);
    const parte = (n: number | undefined, uno: string, varios: string) => (n ? [n === 1 ? `1 ${uno}` : `${cantidad(n)} ${varios}`] : []);
    const partes = [...parte(r?.nuevas, "nueva", "nuevas"), ...parte(r?.cambian, "cambiada", "cambiadas"), ...parte(r?.deBaja, "de baja", "de baja")];
    onImportadas(`Mercancías peligrosas al día: ${partes.join(", ")}.`);
  }

  return (
    <Modal titulo="Importar mercancías peligrosas" ancho={960} onGuardar={importar} onCerrar={onCerrar} textoGuardar={cambia > 0 ? `Importar ${mercancias(cambia)}` : "Importar"}>
      <div className="cabecera-pedido">
        <CampoFichero id="ip_fichero" onElegir={(f) => void elegir(f)} />
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevas} onChange={(e) => setAnadirNuevas(e.target.checked)} />
          Crear las que no existen
        </label>
        <label className="casilla">
          <input type="checkbox" checked={listaCompleta} onChange={(e) => setListaCompleta(e.target.checked)} />
          Lista ADR completa: se dan de baja las ausentes
        </label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !previa && <p className="vacio-ficha">Leyendo el fichero…</p>}
      {!previa && !leyendo && !error && (
        <p className="nota-precios">Admite la Tabla A del ADR en Excel del Ministerio de Transportes o una lista propia con número ONU, designación, clase y resto de columnas.</p>
      )}
      {previa && <Previa previa={previa} leyendo={leyendo} />}
    </Modal>
  );
}

function Previa({ previa: p, leyendo }: { previa: ImportacionPeligrosas; leyendo: boolean }) {
  const cifras = [
    { nombre: "En el fichero", n: p.leidas }, { nombre: "Nuevas", n: p.nuevas }, { nombre: "Cambian", n: p.cambian }, { nombre: "Sin cambios", n: p.iguales },
    ...(p.noEstan > 0 ? [{ nombre: "No incluidos", n: p.noEstan }] : []), { nombre: "Se dan de baja", n: p.deBaja },
    ...(p.noTransportables > 0 ? [{ nombre: "Prohibidas o fuera del ADR", n: p.noTransportables }] : []),
  ];
  return (
    <div aria-busy={leyendo}>
      <dl className="cifras-existencias">
        {cifras.map((c) => <div key={c.nombre}><dt>{c.nombre}</dt><dd><strong>{cantidad(c.n)}</strong></dd></div>)}
      </dl>
      {p.sinRelevo.length > 0 && (
        <>
          <h3 className="seccion-ficha">En uso y ausentes</h3>
          <p className="nota-precios">Quedarán de baja al importar. Sus artículos las conservan hasta asignarles la vigente.</p>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Mercancías en uso que se dan de baja">
              <thead><tr><th>Nº ONU</th><th>Designación</th><th className="num">Artículos</th></tr></thead>
              <tbody>
                {p.sinRelevo.map((m) => (
                  <tr key={m.id}>
                    <td className="mono codigo-mercancia" data-titulo="Nº ONU">{nombrePeligrosa(m)}</td>
                    <td className="texto" data-titulo="Designación">{m.designacion}</td>
                    <td className="num" data-titulo="Artículos">{m.articulos}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
      {p.cambios.length > 0 && (
        <>
          <h3 className="seccion-ficha">Cambios</h3>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Mercancías modificadas">
              <thead><tr><th>Nº ONU</th><th>Designación</th><th>Clase</th><th className="num">Artículos</th><th>Situación</th></tr></thead>
              <tbody>
                {p.cambios.map((m, i) => (
                  <tr key={i}>
                    <td className="mono codigo-mercancia" data-titulo="Nº ONU">{nombrePeligrosa(m)}</td>
                    <td className="texto" data-titulo="Designación">{m.designacion}</td>
                    <td data-titulo="Clase">{m.clase}</td>
                    <td className="num" data-titulo="Artículos">{m.articulos || "—"}</td>
                    <td data-titulo="Situación">{m.nueva ? <span className="pill ok">Nueva</span> : <><span className="pill warn">Cambia</span> {m.cambia.join(", ")}</>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {p.nuevas + p.cambian > p.cambios.length && <p className="nota-precios">Se muestran {p.cambios.length} de {cantidad(p.nuevas + p.cambian)}, las que se usan primero.</p>}
        </>
      )}
      {p.conError > 0 && (
        <>
          <h3 className="seccion-ficha">No se han podido leer ({cantidad(p.conError)})</h3>
          <ul className="errores-importacion">{p.errores.map((e, i) => <li key={i}>Fila {e.fila}: {e.mensaje}</li>)}</ul>
        </>
      )}
    </div>
  );
}
