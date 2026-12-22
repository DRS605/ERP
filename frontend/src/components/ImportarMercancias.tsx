import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import { anioActual } from "../lib/hoy";
import { codigoConEspacios, type ImportacionMercancias } from "../lib/mercancias";
import { DescripcionMercancia } from "./DescripcionMercancia";
import { CampoFichero, leerBase64 } from "./LecturaTarifa";
import { Modal } from "./Modal";

interface Props {
  onCerrar: () => void;
  onImportados: (mensaje: string) => void;
}

/** «1 código», «23 códigos». */
const codigos = (n: number) => (n === 1 ? "1 código" : `${cantidad(n)} códigos`);

/** Pone al día los códigos con la nomenclatura del año, o con una lista propia. Enseña antes qué cambia y qué deja de valer. */
export function ImportarMercancias({ onCerrar, onImportados }: Props) {
  const [fichero, setFichero] = useState<{ contenido: string; version: number } | null>(null);
  const [anadirNuevos, setAnadirNuevos] = useState(true);
  const [completa, setCompleta] = useState(false);
  const [anio, setAnio] = useState(String(anioActual()));
  const [previa, setPrevia] = useState<ImportacionMercancias | null>(null);
  const [leyendo, setLeyendo] = useState(false);
  const [error, setError] = useState("");

  const anioValido = /^20\d\d$/.test(anio);
  const faltaAnio = completa && !anioValido;
  const leer = (previsualizar: boolean) =>
    api.post<ImportacionMercancias>("/codigos-mercancia/importar", { contenidoBase64: fichero?.contenido ?? null, anadirNuevos, anio: completa ? Number(anio) : null, previsualizar });

  useEffect(() => {
    if (!fichero || faltaAnio) return;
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
  }, [fichero?.version, anadirNuevos, completa, completa ? anio : null]);

  async function elegir(f: File | undefined) {
    if (!f) return;
    try {
      const contenido = await leerBase64(f);
      // «Estruc_NC2026.xlsx» es la de ese año.
      const suyo = /20\d\d/.exec(f.name)?.[0];
      if (suyo) setAnio(suyo);
      setPrevia(null);
      setFichero((antes) => ({ contenido, version: (antes?.version ?? 0) + 1 }));
    } catch (e) {
      setError((e as Error).message);
    }
  }

  const cambia = previa ? previa.nuevos + previa.cambian + previa.terminan : 0;
  async function importar() {
    if (!fichero) throw new Error("Elige el fichero.");
    if (faltaAnio) throw new Error("Indica de qué año es la nomenclatura.");
    if (leyendo || !previa) throw new Error(error || "Espera a que se lea el fichero.");
    if (cambia === 0) throw new Error("El fichero no cambia ningún código.");
    const r = await leer(false);
    const parte = (n: number | undefined, uno: string, varios: string) => (n ? [n === 1 ? `1 ${uno}` : `${cantidad(n)} ${varios}`] : []);
    const partes = [...parte(r?.nuevos, "nuevo", "nuevos"), ...parte(r?.cambian, "cambiado", "cambiados"), ...parte(r?.terminan, "que deja de valer", "que dejan de valer")];
    onImportados(`Códigos al día: ${partes.join(", ")}.`);
  }

  return (
    <Modal titulo="Importar códigos de mercancía" ancho={960} onGuardar={importar} onCerrar={onCerrar} textoGuardar={cambia > 0 ? `Importar ${codigos(cambia)}` : "Importar"}>
      <div className="cabecera-pedido">
        <CampoFichero id="im_fichero" onElegir={(f) => void elegir(f)} />
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevos} onChange={(e) => setAnadirNuevos(e.target.checked)} />
          Dar de alta los códigos que no están
        </label>
        <div className="casilla-anio">
          <label className="casilla">
            <input type="checkbox" checked={completa} onChange={(e) => setCompleta(e.target.checked)} />
            Es la nomenclatura completa de un año: los códigos que no vienen dejan de valer
          </label>
          {completa && <input className="num" inputMode="numeric" maxLength={4} aria-label="Año de la nomenclatura" value={anio} onChange={(e) => setAnio(e.target.value.trim())} />}
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {faltaAnio && <p className="aviso error" role="alert">Indica de qué año es la nomenclatura.</p>}
      {leyendo && !previa && <p className="vacio-ficha">Leyendo el fichero…</p>}
      {!previa && !leyendo && !error && (
        <p className="nota-precios">Vale el fichero de la nomenclatura combinada que publica cada año la Agencia Tributaria, o una lista propia con el código, la descripción y la unidad suplementaria.</p>
      )}
      {previa && <Previa previa={previa} leyendo={leyendo} />}
    </Modal>
  );
}

function Previa({ previa: p, leyendo }: { previa: ImportacionMercancias; leyendo: boolean }) {
  const cifras = [
    { nombre: "En el fichero", n: p.leidos }, { nombre: "Nuevos", n: p.nuevos }, { nombre: "Cambian", n: p.cambian }, { nombre: "Siguen igual", n: p.iguales },
    ...(p.noEstan > 0 ? [{ nombre: "No se añaden", n: p.noEstan }] : []), { nombre: "Dejan de valer", n: p.terminan },
  ];
  return (
    <div aria-busy={leyendo}>
      <dl className="cifras-existencias">
        {cifras.map((c) => <div key={c.nombre}><dt>{c.nombre}</dt><dd><strong>{cantidad(c.n)}</strong></dd></div>)}
      </dl>
      {p.sinRelevo.length > 0 && (
        <>
          <h3 className="seccion-ficha">En uso y ya no valen</h3>
          <p className="nota-precios">Al importar quedan caducados. Sustitúyelos después, en la ficha de cada uno, por el código que les corresponda.</p>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Códigos en uso que dejan de valer">
              <thead><tr><th>Código</th><th>Descripción</th><th className="num">Artículos</th><th className="num">Familias</th></tr></thead>
              <tbody>
                {p.sinRelevo.map((c) => (
                  <tr key={c.id}>
                    <td className="mono" data-titulo="Código">{codigoConEspacios(c.codigo)}</td>
                    <td className="texto" data-titulo="Descripción"><DescripcionMercancia texto={c.descripcion} /></td>
                    <td className="num" data-titulo="Artículos">{c.articulos || "—"}</td>
                    <td className="num" data-titulo="Familias">{c.familias || "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
      {p.cambios.length > 0 && (
        <>
          <h3 className="seccion-ficha">Qué cambia</h3>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Códigos que cambian">
              <thead><tr><th>Código</th><th>Descripción</th><th>Unidad suplementaria</th><th className="num">Artículos</th><th>Situación</th></tr></thead>
              <tbody>
                {p.cambios.map((c) => (
                  <tr key={c.codigo}>
                    <td className="mono" data-titulo="Código">{codigoConEspacios(c.codigo)}</td>
                    <td className="texto" data-titulo="Descripción"><DescripcionMercancia texto={c.descripcion} /></td>
                    <td data-titulo="Unidad suplementaria">{c.unidadAnterior !== null && <s>{c.unidadAnterior}</s>} {c.unidadSuplementaria ?? "—"}</td>
                    <td className="num" data-titulo="Artículos">{c.articulos || "—"}</td>
                    <td data-titulo="Situación"><span className={`pill ${c.nuevo ? "ok" : "warn"}`}>{c.nuevo ? "Nuevo" : "Cambia"}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {p.nuevos + p.cambian > p.cambios.length && <p className="nota-precios">Se muestran {p.cambios.length} de {cantidad(p.nuevos + p.cambian)}, los que se usan primero.</p>}
        </>
      )}
      {p.conError > 0 && (
        <>
          <h3 className="seccion-ficha">No se han podido leer ({cantidad(p.conError)})</h3>
          <ul className="errores-importacion">{p.errores.map((e) => <li key={e.fila}>Fila {e.fila}: {e.mensaje}</li>)}</ul>
        </>
      )}
    </div>
  );
}
