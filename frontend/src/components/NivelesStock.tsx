import { useState } from "react";
import { cantidad } from "../lib/format";
import { conCuanto, MESES, nivelVacio, revisarNivel, temporada, type EstadoNiveles, type FilaNivel } from "../lib/nivelesStock";
import { numeroDeTexto } from "../lib/tabla";
import type { Opcion } from "../lib/tipos";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  estado: EstadoNiveles;
  proveedores: Opcion[];
  unidad: string;
}

/** Niveles del artículo por almacén o temporada: cuánto debe haber en cada sitio y si se compra o se trae de otro almacén. */
export function NivelesStock({ estado, proveedores, unidad }: Props) {
  const { filas, setFilas, almacenes, puede } = estado;
  const [abierto, setAbierto] = useState<FilaNivel | null>(null);
  if (!estado.ve) return null;
  const almacen = (id: string) => almacenes.find((a) => a.id === id)?.nombre ?? "otro almacén";
  const donde = (f: FilaNivel) => (f.almacenId ? almacen(f.almacenId) : "Toda la empresa");
  const como = (f: FilaNivel) => {
    const multiplo = numeroDeTexto(f.multiplo) ?? 0;
    const de = f.reponer === "Traspaso" ? `Traspaso desde ${almacen(f.almacenOrigenId)}` : f.proveedorId ? `Compra a ${proveedores.find((p) => p.id === f.proveedorId)?.nombre ?? "un proveedor"}` : "Compra al proveedor habitual";
    return multiplo > 0 ? `${de}, de ${cantidad(multiplo)} en ${cantidad(multiplo)}` : de;
  };
  function anadir() {
    setAbierto(nivelVacio(almacenes.find((a) => !filas.some((f) => f.almacenId === a.id))?.id ?? ""));
  }

  return (
    <>
      <h3 className="seccion-ficha">Reposición por almacén o temporada</h3>
      {estado.fallo ? (
        <p className="ayuda-error" role="alert">No se han podido leer los niveles. Abre de nuevo la ficha.</p>
      ) : estado.cargando ? (
        <p className="vacio-ficha">Cargando…</p>
      ) : (
        <>
          {filas.length === 0 && <p className="vacio-ficha">Los niveles generales se aplican a las existencias de toda la empresa.</p>}
          {filas.length > 0 && (
            <div className="tabla-desplazable">
              <table className="tabla-ficha tabla-niveles" aria-label="Niveles por almacén o temporada">
                <thead>
                  <tr>
                    <th>Almacén</th><th>Vigencia</th><th className="num">Mínimo</th><th className="num">Máximo</th><th>Punto de pedido</th><th>Reposición</th><th aria-label="Acciones" />
                  </tr>
                </thead>
                <tbody>
                  {filas.map((f) => {
                    const cual = `${donde(f)}, ${temporada(f).toLowerCase()}`;
                    return (
                      <tr key={f.clave}>
                        <td data-titulo="Almacén"><strong>{donde(f)}</strong></td>
                        <td data-titulo="Fecha">{temporada(f)}</td>
                        <td data-titulo="Mínimo" className="num">{f.minimo && cantidadCon(numeroDeTexto(f.minimo) ?? 0, unidad)}</td>
                        <td data-titulo="Máximo" className="num">{f.maximo && cantidadCon(numeroDeTexto(f.maximo) ?? 0, unidad)}</td>
                        <td data-titulo="Punto de pedido">{conCuanto(f, unidad)}</td>
                        <td data-titulo="Reposición">{como(f)}</td>
                        <td className="acciones-fila">
                          {puede && (
                            <>
                              <button type="button" className="btn small secondary" aria-label={`Editar el nivel de ${cual}`} onClick={() => setAbierto(f)}>Editar</button>
                              <button type="button" className="btn small ghost" aria-label={`Quitar el nivel de ${cual}`} onClick={() => setFilas(filas.filter((x) => x.clave !== f.clave))}>✕</button>
                            </>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
          {puede && <button type="button" className="btn small secondary boton-seccion" onClick={anadir}>+ Añadir nivel</button>}
        </>
      )}
      {abierto && (
        <DialogoNivel fila={abierto} filas={filas} estado={estado} proveedores={proveedores} unidad={unidad} onCerrar={() => setAbierto(null)}
          onAceptar={(f) => {
            setFilas(filas.some((x) => x.clave === f.clave) ? filas.map((x) => (x.clave === f.clave ? f : x)) : [...filas, f]);
            setAbierto(null);
          }} />
      )}
    </>
  );
}

function DialogoNivel({ fila, filas, estado, proveedores, unidad, onCerrar, onAceptar }: {
  fila: FilaNivel; filas: FilaNivel[]; estado: EstadoNiveles; proveedores: Opcion[]; unidad: string; onCerrar: () => void; onAceptar: (f: FilaNivel) => void;
}) {
  const [f, setF] = useState(fila);
  const { almacenes } = estado;
  const poner = (cambio: Partial<FilaNivel>) => setF((x) => ({ ...x, ...cambio }));
  const numero = (campo: "minimo" | "maximo" | "stockSeguridad" | "puntoPedido" | "plazoEntregaDias" | "multiplo", etiqueta: string, nota?: string) => (
    <Campo etiqueta={etiqueta} id={`nv_${campo}`}>
      <input id={`nv_${campo}`} className="num" inputMode="decimal" value={f[campo]} onChange={(e) => poner({ [campo]: e.target.value })} />
      {nota && <p className="nota-campo">{nota}</p>}
    </Campo>
  );
  const mes = (campo: "desdeMes" | "hastaMes", etiqueta: string) => (
    <Campo etiqueta={etiqueta} id={`nv_${campo}`} ancho={1}>
      <select id={`nv_${campo}`} value={f[campo]} onChange={(e) => poner({ [campo]: e.target.value })}>
        {MESES.map((m, i) => <option key={m} value={i + 1}>{m}</option>)}
      </select>
    </Campo>
  );
  const origenes = almacenes.filter((a) => a.id !== f.almacenId);

  return (
    <Modal titulo="Nivel de stock" ancho={780} textoGuardar="Aceptar" onCerrar={onCerrar}
      onGuardar={async () => {
        const fallo = revisarNivel(f, filas, (id) => almacenes.find((a) => a.id === id)?.nombre ?? "el almacén");
        if (fallo) throw new Error(fallo);
        onAceptar(f);
      }}>
      <div className="rejilla">
        <Campo etiqueta="Almacén" id="nv_almacen">
          <select id="nv_almacen" value={f.almacenId}
            onChange={(e) => poner({ almacenId: e.target.value, ...(e.target.value ? {} : { reponer: "Compra" as const }), ...(e.target.value === f.almacenOrigenId ? { almacenOrigenId: "" } : {}) })}>
            <option value="">Toda la empresa</option>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Fecha" id="nv_cuando">
          <select id="nv_cuando" value={f.desdeMes ? "temporada" : ""} onChange={(e) => poner(e.target.value ? { desdeMes: "1", hastaMes: "12" } : { desdeMes: "", hastaMes: "" })}>
            <option value="">Todo el año</option>
            <option value="temporada">En una temporada</option>
          </select>
        </Campo>
        {f.desdeMes && <>{mes("desdeMes", "Desde")}{mes("hastaMes", "Hasta")}</>}
        <h3 className="seccion-ficha">Niveles{unidad ? `, en ${unidadPara(2, unidad)}` : ""}</h3>
        {numero("minimo", "Stock mínimo")}
        {numero("maximo", "Stock máximo")}
        {numero("stockSeguridad", "Stock de seguridad")}
        {numero("puntoPedido", "Punto de pedido", f.puntoPedido.trim() ? undefined : "Vacío, se calcula con el consumo, el plazo y el stock de seguridad.")}
        {numero("plazoEntregaDias", "Plazo (días)", f.plazoEntregaDias.trim() || f.reponer === "Traspaso" ? undefined : "Vacío, el de la ficha.")}
        {numero("multiplo", "En múltiplos de")}
        <h3 className="seccion-ficha">Reposición</h3>
        <Campo etiqueta="Reposición" id="nv_reponer">
          <select id="nv_reponer" value={f.reponer} onChange={(e) => poner({ reponer: e.target.value as FilaNivel["reponer"], almacenOrigenId: origenes.length === 1 ? origenes[0].id : f.almacenOrigenId })}>
            <option value="Compra">Comprando</option>
            {f.almacenId && origenes.length > 0 && <option value="Traspaso">Con un traspaso</option>}
          </select>
        </Campo>
        {f.reponer === "Traspaso" ? (
          <Campo etiqueta="Desde el almacén" id="nv_origen" ancho={4}>
            <select id="nv_origen" value={f.almacenOrigenId} onChange={(e) => poner({ almacenOrigenId: e.target.value })}>
              <option value="">Seleccionar</option>
              {origenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
            </select>
          </Campo>
        ) : (
          <Campo etiqueta="Proveedor" id="nv_proveedor" ancho={4}>
            <SelectorMaestro id="nv_proveedor" valor={f.proveedorId} opciones={proveedores} vacioTexto="El habitual del artículo" onCambio={(v) => poner({ proveedorId: v })} />
          </Campo>
        )}
      </div>
    </Modal>
  );
}
