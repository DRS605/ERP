import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/cartasPorte";
import { fecha } from "../lib/format";
import {
  articulos, articulosQueCambian, CAMPOS_TARIFA, contarFilas, ESTADOS_FILA, NOMBRE_ESTADO, porcentaje, porUnidad, type CampoTarifa, type EstadoFila, type LecturaTarifa, type LineaTarifa, type MapaTarifa,
} from "../lib/preciosCompra";
import { enDivisa } from "../lib/proveedoresArticulo";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "./Modal";

/** Filas que se enseñan de una vez: una tarifa puede traer miles. */
const FILAS_VISIBLES = 200;

function leerBase64(fichero: File): Promise<string> {
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result).split(",")[1] ?? "");
    lector.onerror = () => rechazar(new Error("No se pudo leer el fichero."));
    lector.readAsDataURL(fichero);
  });
}

interface Props {
  proveedores: { id: string; nombre: string }[];
  /** El proveedor ya elegido. */
  proveedorId?: string;
  onCerrar: () => void;
  onAplicada: (mensaje: string, proveedorId: string) => void;
}

/** Lee la tarifa de un proveedor en Excel o CSV: reconoce sus columnas, enseña qué cambia en cada artículo y, al confirmar, pone los precios. */
export function ImportarTarifaProveedor({ proveedores, proveedorId = "", onCerrar, onAplicada }: Props) {
  const [proveedor, setProveedor] = useState(proveedorId);
  const [fichero, setFichero] = useState<{ nombre: string; contenido: string } | null>(null);
  /** Columnas que ha elegido el usuario; null = las que se reconozcan. */
  const [mapa, setMapa] = useState<MapaTarifa | null>(null);
  const [desde, setDesde] = useState(hoyIso());
  const [hasta, setHasta] = useState("");
  const [divisa, setDivisa] = useState("");
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  const [anadirNuevos, setAnadirNuevos] = useState(true);
  const [costeFicha, setCosteFicha] = useState(true);
  const [lectura, setLectura] = useState<LecturaTarifa | null>(null);
  const [verColumnas, setVerColumnas] = useState(false);
  const [leyendo, setLeyendo] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);

  const peticion = {
    proveedorId: proveedor, nombre: fichero?.nombre ?? null, contenidoBase64: fichero?.contenido ?? null, mapa, desde: desde || null, hasta: hasta || null, divisa: divisa || null, anadirNuevos, costeFicha: costeFicha && !hasta,
  };
  const listo = !!proveedor && !!fichero;
  // El fichero no va en la dependencia: basta con saber que es otro.
  const [version, setVersion] = useState(0);
  const cambio = JSON.stringify({ ...peticion, contenidoBase64: version });

  useEffect(() => {
    if (!listo) return;
    let vivo = true;
    setLeyendo(true);
    setError("");
    api.post<LecturaTarifa>("/precios-compra/importar", { ...peticion, previsualizar: true })
      .then((r) => {
        if (!vivo) return;
        setLectura(r);
        if (r.falta) setVerColumnas(true);
      })
      .catch((e: Error) => {
        if (!vivo) return;
        setLectura(null);
        setError(e.message || "No se pudo leer la tarifa.");
      })
      .finally(() => vivo && setLeyendo(false));
    return () => {
      vivo = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cambio, listo]);

  async function elegir(f: File | undefined) {
    if (!f) return;
    try {
      const contenido = await leerBase64(f);
      setFichero({ nombre: f.name, contenido });
      setMapa(null);
      setLectura(null);
      setVersion((v) => v + 1);
    } catch (e) {
      setError((e as Error).message);
    }
  }

  function ponerColumna(campo: CampoTarifa, texto: string) {
    const nuevo: MapaTarifa = { ...(mapa ?? lectura?.mapa ?? {}) };
    if (texto === "") delete nuevo[campo];
    else nuevo[campo] = Number(texto);
    setMapa(nuevo);
  }

  const cambian = lectura?.tarifa ? articulosQueCambian(lectura.tarifa) : 0;

  async function guardar() {
    if (!proveedor) throw new Error("Elige el proveedor.");
    if (!fichero) throw new Error("Elige el fichero de la tarifa.");
    if (leyendo || !lectura) throw new Error(error || "Espera a que se lea la tarifa.");
    if (lectura.falta) throw new Error(lectura.falta);
    if (cambian === 0) throw new Error("La tarifa no cambia ningún precio.");
    const r = await api.post<LecturaTarifa>("/precios-compra/importar", { ...peticion, mapa: lectura.mapa, previsualizar: false });
    const hechos = r.tarifa ? articulosQueCambian(r.tarifa) : 0;
    onAplicada(`Tarifa aplicada a ${articulos(hechos)}.${r.tarifa && r.tarifa.costesFicha > 0 ? ` Coste de la ficha cambiado en ${articulos(r.tarifa.costesFicha)}.` : ""}`, proveedor);
  }

  return (
    <Modal titulo="Importar tarifa de proveedor" ancho={1000} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={cambian > 0 ? `Aplicar a ${articulos(cambian)}` : "Aplicar tarifa"}>
      <div className="cabecera-pedido">
        <div className="ancha">
          <label htmlFor="it_proveedor">Proveedor</label>
          <select id="it_proveedor" value={proveedor} onChange={(e) => setProveedor(e.target.value)}>
            <option value="">Elegir</option>
            {proveedores.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </div>
        <div className="ancha">
          <label htmlFor="it_fichero">Fichero de Excel o CSV</label>
          <input id="it_fichero" type="file" accept=".xlsx,.csv,.txt,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={(e) => void elegir(e.target.files?.[0])} />
        </div>
        <div>
          <label htmlFor="it_desde">Desde</label>
          <input id="it_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
        <div>
          <label htmlFor="it_hasta" title="Con fecha de fin es una oferta: al acabar vuelve la tarifa">Hasta</label>
          <input id="it_hasta" type="date" value={hasta} min={desde} onChange={(e) => setHasta(e.target.value)} />
        </div>
        <div className="ancha">
          <label htmlFor="it_divisa">Divisa de los precios</label>
          <select id="it_divisa" value={divisa} onChange={(e) => setDivisa(e.target.value)}>
            <option value="">La de cada artículo con el proveedor</option>
            {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
          </select>
        </div>
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevos} onChange={(e) => setAnadirNuevos(e.target.checked)} />
          Añadir el proveedor a los artículos que no lo tienen
        </label>
        {!hasta && (
          <label className="casilla">
            <input type="checkbox" checked={costeFicha} onChange={(e) => setCosteFicha(e.target.checked)} />
            Cambiar el precio de compra de la ficha si es el proveedor habitual
          </label>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !lectura && <p className="vacio-ficha">Leyendo la tarifa…</p>}
      {lectura && (
        <div aria-busy={leyendo}>
          <h3 className="seccion-ficha">
            Columnas{" "}
            <button type="button" className="enlace" aria-expanded={verColumnas} onClick={() => setVerColumnas(!verColumnas)}>{verColumnas ? "Ocultar" : "Ver o cambiar"}</button>
          </h3>
          {lectura.falta && <p className="aviso error" role="alert">{lectura.falta}</p>}
          {verColumnas ? (
            <div className="columnas-tarifa">
              {CAMPOS_TARIFA.map(({ campo, nombre }) => (
                <div key={campo}>
                  <label htmlFor={`it_col_${campo}`}>{nombre}</label>
                  <select id={`it_col_${campo}`} value={lectura.mapa[campo] ?? ""} onChange={(e) => ponerColumna(campo, e.target.value)}>
                    <option value="">No viene</option>
                    {lectura.columnas.map((c) => <option key={c.indice} value={c.indice}>{c.nombre}{c.ejemplo ? ` (${c.ejemplo.slice(0, 24)})` : ""}</option>)}
                  </select>
                </div>
              ))}
            </div>
          ) : (
            <p className="nota-precios">
              {CAMPOS_TARIFA.filter((c) => lectura.mapa[c.campo] !== undefined).map((c) => `${c.nombre}: ${lectura.columnas.find((x) => x.indice === lectura.mapa[c.campo])?.nombre ?? "—"}`).join(" · ")}
            </p>
          )}
          {lectura.tarifa && <FilasTarifa lectura={lectura} pedido={desde} />}
        </div>
      )}
    </Modal>
  );
}

function FilasTarifa({ lectura, pedido }: { lectura: LecturaTarifa; pedido: string }) {
  const tarifa = lectura.tarifa!;
  const [estado, setEstado] = useState<EstadoFila | "NoVienen" | null>(null);
  const [todas, setTodas] = useState(false);
  const elegidas = estado && estado !== "NoVienen" ? tarifa.lineas.filter((l) => l.estado === estado) : tarifa.lineas;
  const visibles = todas ? elegidas : elegidas.slice(0, FILAS_VISIBLES);
  return (
    <>
      <h3 className="seccion-ficha">Qué cambia</h3>
      <div className="segmentado separado" role="group" aria-label="Filas de la tarifa">
        <button type="button" className={estado === null ? "activo" : ""} aria-pressed={estado === null} onClick={() => setEstado(null)}>Todas <span className="cuenta">{tarifa.lineas.length}</span></button>
        {ESTADOS_FILA.filter((e) => contarFilas(tarifa.lineas, e.valor) > 0).map((e) => (
          <button key={e.valor} type="button" className={estado === e.valor ? "activo" : ""} aria-pressed={estado === e.valor} onClick={() => setEstado(e.valor)}>
            {e.nombre} <span className="cuenta">{contarFilas(tarifa.lineas, e.valor)}</span>
          </button>
        ))}
        {tarifa.noVienen.length > 0 && (
          <button type="button" className={estado === "NoVienen" ? "activo" : ""} aria-pressed={estado === "NoVienen"} onClick={() => setEstado("NoVienen")}>
            No vienen <span className="cuenta">{tarifa.noVienen.length}</span>
          </button>
        )}
      </div>
      {estado === "NoVienen" ? (
        <>
          <p className="nota-precios">Se le compran al proveedor y no están en su tarifa. Conservan el precio que tenían.</p>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Artículos que no vienen en la tarifa">
              <thead><tr><th>Código</th><th>Artículo</th><th>Su referencia</th></tr></thead>
              <tbody>{tarifa.noVienen.map((a) => <tr key={a.productoId}><td className="mono">{a.referencia ?? "—"}</td><td className="texto">{a.articulo}</td><td className="mono">{a.referenciaProveedor ?? "—"}</td></tr>)}</tbody>
            </table>
          </div>
        </>
      ) : (
        <div className="tabla-desplazable previo-precios">
          <table className="tabla-ficha tabla-riesgo" aria-label="Filas de la tarifa">
            <thead><tr><th>Fila</th><th>En la tarifa</th><th>Artículo</th><th>Cantidad</th><th className="num">Ahora</th><th className="num">Queda</th><th className="num">Variación</th><th>Desde</th><th>Situación</th></tr></thead>
            <tbody>{visibles.map((l) => <FilaDeTarifa key={l.fila} l={l} pedido={pedido} />)}</tbody>
          </table>
          {visibles.length < elegidas.length && (
            <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver las {elegidas.length} filas</button>
          )}
        </div>
      )}
    </>
  );
}

function FilaDeTarifa({ l, pedido }: { l: LineaTarifa; pedido: string }) {
  const tono = ESTADOS_FILA.find((e) => e.valor === l.estado)?.tono;
  return (
    <tr>
      <td className="num" data-titulo="Fila">{l.fila}</td>
      <td className="texto" data-titulo="En la tarifa">
        {l.codigo ? <span className="mono">{l.codigo}</span> : "—"}
        {l.descripcion && <span className="detalle-cliente">{l.descripcion}</span>}
      </td>
      <td className="texto" data-titulo="Artículo">
        {l.articulo ? <>{l.referencia && <span className="mono">{l.referencia} </span>}{l.articulo}</> : "—"}
        {l.avisos.map((a) => <span key={a} className="detalle-cliente mal">{a}</span>)}
      </td>
      <td data-titulo="Cantidad">{l.cantidadDesde > 0 ? `${cantidadCon(l.cantidadDesde)} o más` : "—"}</td>
      <td className="num" data-titulo="Ahora">{l.anterior === null ? "—" : enDivisa(l.anterior, l.divisa ?? "")}</td>
      <td className="num" data-titulo="Queda">
        {l.nuevo === null ? "—" : <strong>{enDivisa(l.nuevo, l.divisa ?? "")}</strong>}
        {l.nuevo !== null && l.unidad && <span className="detalle-cliente">por {porUnidad(l.precioPor, l.unidad)}</span>}
      </td>
      <td className="num" data-titulo="Variación">{l.variacion ? porcentaje(l.variacion) : "—"}</td>
      <td data-titulo="Desde">{l.desde ? <span className={l.desde !== pedido ? "mal" : undefined}>{fecha(l.desde)}</span> : "—"}</td>
      <td data-titulo="Situación"><span className={`pill ${tono ?? ""}`.trim()}>{NOMBRE_ESTADO[l.estado]}</span></td>
    </tr>
  );
}
