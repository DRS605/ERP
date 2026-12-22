import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eurPrecio } from "../lib/format";
import { consultaDueno, type DuenoPrecios, type EspecialDeArticulo, type HojaPrecios, type PreciosEspecialesDe } from "../lib/preciosEspeciales";
import { sesion } from "../lib/sesion";
import { porUnidad, textoPrecio, type LineaPrecios } from "../lib/tarifas";
import { BuscadorCliente } from "./BuscadorCliente";
import { DialogoPrecios } from "./DialogoPrecios";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Con más de estos, los que no son del propio artículo se enseñan al pedirlos. */
const SIN_PLEGAR = 6;

/** De dónde le viene: suyo, del artículo del que es variante, de su familia o de todos. */
const deDonde = (l: LineaPrecios, productoId: string) =>
  l.ambito === "Articulo" ? (l.productoId === productoId ? "Suyo" : "Del artículo del que es variante") : l.ambito === "Familia" ? `Por su familia, ${l.nombre}` : "Para todos los artículos";

interface Abierta { dueno: DuenoPrecios; soloEmpresa: boolean; nombre: string; tarifaId: string | null; hoja: HojaPrecios | null; linea: LineaPrecios | null }

/** Los clientes y los tipos de cliente que tienen un precio especial para un artículo. Se guarda al aceptar cada uno. */
export function EspecialesArticulo({ productoId, nombre, unidad, soloLectura }: { productoId: string; nombre: string; unidad: string; soloLectura: boolean }) {
  const [filas, setFilas] = useState<EspecialDeArticulo[] | null>(null);
  const [error, setError] = useState("");
  const [todos, setTodos] = useState(false);
  const [eligiendo, setEligiendo] = useState(false);
  const [abierta, setAbierta] = useState<Abierta | null>(null);
  const cargar = useCallback(() => {
    api.get<EspecialDeArticulo[]>(`/productos/${productoId}/precios-especiales`).then((l) => { setFilas(Array.isArray(l) ? l : []); setError(""); }).catch((e: Error) => setError(e.message));
  }, [productoId]);
  useEffect(cargar, [cargar]);

  // Las reglas de sus precios y su tarifa se leen al abrir: dicen en qué divisa van y de dónde parten.
  async function abrir(dueno: DuenoPrecios, soloEmpresa: boolean) {
    try {
      const e = await api.get<PreciosEspecialesDe>(`/precios-especiales?${consultaDueno(dueno)}`);
      const hoja = (soloEmpresa ? e?.deLaEmpresa : e?.delGrupo) ?? null;
      setAbierta({ dueno, soloEmpresa, nombre: e?.nombre ?? "", tarifaId: e?.tarifaId ?? null, hoja, linea: hoja?.precios.find((l) => l.productoId === productoId) ?? null });
      setError("");
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se han podido leer sus precios.");
    }
  }

  if (filas === null) return error ? <p className="ayuda-error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
  const suyos = filas.filter((f) => f.linea.ambito === "Articulo");
  const plegados = !todos && filas.length > SIN_PLEGAR ? filas.length - suyos.length : 0;
  const visibles = plegados > 0 ? suyos : filas;
  return (
    <>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {filas.length === 0 ? <p className="vacio-ficha">Ningún cliente tiene un precio especial para este artículo.</p> : visibles.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Precios especiales">
            <thead><tr><th>Para</th><th>Precio</th><th className="num">Neto sin IVA por {unidad}</th><th className="num">Margen</th><th>De dónde sale</th><th aria-label="Acciones" /></tr></thead>
            <tbody>
              {visibles.map((f) => {
                const hoy = f.linea.precios.filter((p) => p.vigente);
                const suyo = f.linea.productoId === productoId;
                return (
                  <tr key={f.id} className={f.vigente ? undefined : "fila-apagada"}>
                    <td data-titulo="Para">
                      {f.codigo && <span className="mono">{f.codigo} </span>}{f.nombre}
                      {f.tipoClienteId && <span className="pill info">Tipo de cliente</span>}
                      {f.soloEmpresa && <span className="pill">Solo {sesion.empresa?.razonSocial ?? "esta empresa"}</span>}
                      {!f.vigente && <span className="pill">No vale hoy</span>}
                    </td>
                    <td data-titulo="Precio">
                      {hoy.length > 0 ? <>{textoPrecio(hoy[0], f.divisa, "Tarifa")}{f.linea.unidad && hoy[0].precio !== null && ` por ${porUnidad(f.linea.unidad, f.linea.precioPor)}`}</> : "Hoy no tiene"}
                      {hoy.length > 1 && <span className="dato-menor">{hoy.length} precios por cantidad</span>}
                    </td>
                    <td data-titulo="Neto sin IVA" className="num">{f.linea.hoy?.sinIva != null ? eurPrecio(f.linea.hoy.sinIva) : ""}</td>
                    <td data-titulo="Margen" className="num">{f.linea.hoy?.margen != null && <span className={f.linea.hoy.margen < 0 ? "neg" : undefined}>{f.linea.hoy.margen.toLocaleString("es-ES")} %</span>}</td>
                    <td data-titulo="De dónde sale">{deDonde(f.linea, productoId)}</td>
                    <td className="acciones-fila">
                      {(suyo || !soloLectura) && (
                        <button type="button" className="btn small secondary" aria-label={`${!suyo ? "Poner" : soloLectura ? "Ver" : "Editar"} el precio de ${f.nombre}`}
                          onClick={() => void abrir(f.clienteId ? { clienteId: f.clienteId } : { tipoClienteId: f.tipoClienteId! }, f.soloEmpresa)}>{!suyo ? "Poner precio" : soloLectura ? "Ver" : "Editar"}</button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {plegados > 0 && (
        <p className="nota-campo">
          {plegados === 1 ? "Otro tiene un precio" : `Otros ${plegados} tienen un precio`} por su familia o para todos los artículos. <button type="button" className="enlace" onClick={() => setTodos(true)}>Ver{plegados === 1 ? "lo" : "los"}</button>
        </p>
      )}
      {!soloLectura && (
        <div className="pie-lista"><button type="button" className="btn small secondary" onClick={() => setEligiendo(true)}>+ Poner precio a un cliente</button></div>
      )}
      {eligiendo && (
        <Modal titulo="¿A qué cliente?" onCerrar={() => setEligiendo(false)}>
          <Campo etiqueta="Cliente" id="ea_cliente" ancho={6}>
            <BuscadorCliente id="ea_cliente" autoFocus onElegir={(c) => { setEligiendo(false); void abrir({ clienteId: c.id }, false); }} />
          </Campo>
        </Modal>
      )}
      {abierta && (
        <DialogoPrecios titulo={`${nombre} para ${abierta.nombre}`} tarifa={{ divisa: abierta.hoja?.divisa ?? "EUR", preciosConIva: abierta.hoja?.preciosConIva ?? false }} linea={abierta.linea} productoId={productoId}
          soloLectura={soloLectura} sobre={{ tarifaId: abierta.tarifaId, suma: abierta.hoja?.sumaDescuentos ?? true }} textoQuitar="Quitar el precio especial" onCerrar={() => setAbierta(null)}
          onGuardar={async (datos) => {
            await api.put("/precios-especiales/precios", { ...abierta.dueno, soloEmpresa: abierta.soloEmpresa, ...datos });
            setAbierta(null);
            cargar();
          }}
          onQuitar={abierta.linea ? () => {
            api.del(`/tarifas/precios/${abierta.linea!.id}`).then(cargar).catch((e: Error) => setError(e.message));
            setAbierta(null);
          } : undefined} />
      )}
    </>
  );
}
