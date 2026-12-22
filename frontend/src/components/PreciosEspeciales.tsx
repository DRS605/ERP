import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { Articulo } from "../lib/articulos";
import { hoyIso } from "../lib/cartasPorte";
import { cantidad, eurPrecio } from "../lib/format";
import {
  consultaDueno, cuerpoReglas, describirReglas, formularioReglasDe, motivoReglas, ordenDeAplicacion, type DuenoPrecios, type FormularioReglas, type HojaPrecios, type PreciosEspecialesDe,
} from "../lib/preciosEspeciales";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { numeroDeTexto } from "../lib/tabla";
import { explicaPrecio, precioConIva, type LineaPrecios, type PrecioResuelto } from "../lib/tarifas";
import type { Cliente } from "../lib/tipos";
import type { TipoTercero } from "../lib/tiposTercero";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { BuscadorCliente } from "./BuscadorCliente";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { HistoricoPrecios, TablaPrecios } from "./TablaPrecios";

interface Props {
  dueno: DuenoPrecios;
  /** Cuántos tiene, para el título de la pestaña. */
  onContar?: (precios: number) => void;
}

/**
 * Los precios especiales de un cliente o de un tipo de cliente: por artículo, familia o todos, en todas las empresas o en una,
 * con sus fechas y sus reglas. Se guardan al aceptar cada uno.
 */
export function PreciosEspeciales({ dueno, onContar }: Props) {
  const [datos, setDatos] = useState<PreciosEspecialesDe | null>(null);
  const [error, setError] = useState("");
  const [aviso, setAviso] = useState("");
  const [elegido, setElegido] = useState<"todas" | "una" | null>(null);
  const [dialogo, setDialogo] = useState<"reglas" | "copiar" | "consultar" | "historico" | null>(null);
  const ir = useIr();
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const consulta = consultaDueno(dueno);
  const cargar = useCallback(() => {
    api.get<PreciosEspecialesDe>(`/precios-especiales?${consulta}`)
      .then((e) => {
        setDatos(e ?? null);
        setError("");
        if (e) onContar?.((e.delGrupo?.precios.length ?? 0) + (e.deLaEmpresa?.precios.length ?? 0));
      })
      .catch((e: Error) => setError(e.message));
  }, [consulta, onContar]);
  useEffect(cargar, [cargar]);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!datos) return <p className="vacio-ficha">Cargando…</p>;

  const cuantos = (h: HojaPrecios | null) => (h?.precios.length ? ` (${h.precios.length})` : "");
  // Se abre por donde haya precios.
  const alcance = elegido ?? (!datos.delGrupo?.precios.length && datos.deLaEmpresa?.precios.length ? "una" : "todas");
  const soloEmpresa = alcance === "una";
  const hoja = soloEmpresa ? datos.deLaEmpresa : datos.delGrupo;
  const empresa = sesion.empresa?.razonSocial ?? "esta empresa";
  const motivo = motivoReglas(hoja, hoyIso());
  const esCliente = !!dueno.clienteId;

  return (
    <>
      <p className="nota-campo">
        {ordenDeAplicacion(datos, dueno)}
        {(datos.deLaEmpresa?.precios.length ?? 0) > 0 && ` Los que son solo de ${empresa} van antes que los de todas las empresas.`}
      </p>
      <div className="reglas-precios">
        <div>
          <label htmlFor="pe_alcance">Valen en</label>
          <select id="pe_alcance" value={alcance} onChange={(e) => { setAviso(""); setElegido(e.target.value as "todas" | "una"); }}>
            <option value="todas">Todas las empresas{cuantos(datos.delGrupo)}</option>
            <option value="una">Solo {empresa}{cuantos(datos.deLaEmpresa)}</option>
          </select>
        </div>
        <ul aria-label="Reglas">
          {describirReglas(hoja).map((r) => <li key={r}>{r}</li>)}
          {motivo && <li><span className="pill warn">{motivo}</span></li>}
          {puedeEditar && <li><button type="button" className="enlace" onClick={() => { setAviso(""); setDialogo("reglas"); }}>Cambiar</button></li>}
        </ul>
        {hoja?.notas && <p>{hoja.notas}</p>}
      </div>
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      <TablaPrecios key={alcance} tarifa={{ divisa: hoja?.divisa ?? "EUR", preciosConIva: hoja?.preciosConIva ?? false }} lineas={hoja?.precios ?? []} puedeEditar={puedeEditar}
        sobre={{ tarifaId: datos.tarifaId, suma: hoja?.sumaDescuentos ?? true }} donde="sus precios especiales" exportarComo={`precios-${datos.nombre}`}
        vacio={esCliente ? "No tiene precios especiales: se le vende con su tarifa." : "No tiene precios especiales."}
        poner={(d) => api.put<LineaPrecios>("/precios-especiales/precios", { ...dueno, soloEmpresa, ...d })} calcular={(calculo) => api.post("/precios-especiales/calcular", { ...dueno, soloEmpresa, calculo })}
        importar={(fichero) => api.post("/precios-especiales/importar", { ...dueno, soloEmpresa, fichero })} onGuardado={cargar} onAbrirArticulo={ir && ((id) => ir(`/productos/${id}`))}>
        {puedeEditar && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("copiar"); }}>Copiar de otro</button>}
        {esCliente && <button type="button" className="btn small secondary" onClick={() => setDialogo("consultar")}>Consultar un precio</button>}
        {ir && <button type="button" className="btn small secondary" onClick={() => ir(`/precios-venta?${esCliente ? `cliente=${dueno.clienteId}` : `tipoCliente=${dueno.tipoClienteId}`}`)}>Lista de precios</button>}
        {hoja && <button type="button" className="btn small secondary" onClick={() => setDialogo("historico")}>Histórico</button>}
      </TablaPrecios>
      {dialogo === "reglas" && (
        <ReglasPrecios hoja={hoja} titulo={soloEmpresa ? `Precios especiales en ${empresa}` : "Precios especiales en todas las empresas"} onCerrar={() => setDialogo(null)}
          onGuardar={async (f) => {
            await api.put("/precios-especiales", cuerpoReglas(f, dueno, soloEmpresa));
            setDialogo(null);
            setAviso("Cambios guardados.");
            cargar();
          }} />
      )}
      {dialogo === "copiar" && (
        <CopiarPrecios dueno={dueno} onCerrar={() => setDialogo(null)}
          onCopiado={(mensaje) => {
            setDialogo(null);
            setAviso(mensaje);
            cargar();
          }} />
      )}
      {dialogo === "consultar" && dueno.clienteId && <ConsultarPrecio clienteId={dueno.clienteId} nombre={datos.nombre} onCerrar={() => setDialogo(null)} />}
      {dialogo === "historico" && hoja && (
        <Modal titulo={`Cambios en los precios especiales de ${datos.nombre}`} ancho={1060} onCerrar={() => setDialogo(null)}>
          <HistoricoPrecios tarifa={hoja} partida="Tarifa" exportarComo={`historico-precios-${datos.nombre}`} informe={dueno.clienteId ? `cliente=${dueno.clienteId}` : `tipoCliente=${dueno.tipoClienteId}`} />
        </Modal>
      )}
    </>
  );
}

function ReglasPrecios({ hoja, titulo, onGuardar, onCerrar }: { hoja: HojaPrecios | null; titulo: string; onGuardar: (f: FormularioReglas) => Promise<void>; onCerrar: () => void }) {
  const [form, setForm] = useState(() => formularioReglasDe(hoja));
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);
  const set = <K extends keyof FormularioReglas>(campo: K, valor: FormularioReglas[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const cambiaSentido = (hoja?.precios.length ?? 0) > 0 && (form.divisa !== hoja!.divisa || form.preciosConIva !== hoja!.preciosConIva);
  return (
    <Modal titulo={titulo} ancho={760} onGuardar={() => onGuardar(form)} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Desde" id="pe_desde" ancho={3}><input id="pe_desde" type="date" value={form.fechaInicio} onChange={(e) => set("fechaInicio", e.target.value)} /></Campo>
        <Campo etiqueta="Hasta" id="pe_hasta" ancho={3}><input id="pe_hasta" type="date" value={form.fechaFin} onChange={(e) => set("fechaFin", e.target.value)} /></Campo>
        <Campo etiqueta="Divisa" id="pe_divisa" ancho={3}>
          <select id="pe_divisa" value={form.divisa} onChange={(e) => set("divisa", e.target.value)}>
            {!divisas.some((d) => d.codigo === form.divisa) && <option>{form.divisa}</option>}
            {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="IVA" id="pe_iva" ancho={3}>
          <select id="pe_iva" value={form.preciosConIva ? "con" : "sin"} onChange={(e) => set("preciosConIva", e.target.value === "con")}>
            <option value="sin">Precios sin IVA</option>
            <option value="con">Precios con IVA incluido</option>
          </select>
        </Campo>
        {cambiaSentido && (
          <p className="nota-campo nota-fila" role="note">
            Los precios que ya hay no se convierten: siguen siendo los mismos números, ahora en {form.divisa} y {form.preciosConIva ? "con IVA" : "sin IVA"}.
          </p>
        )}
        <Campo etiqueta="Sus descuentos" id="pe_suma" ancho={6}>
          <select id="pe_suma" value={form.sumaDescuentos ? "suma" : "sustituye"} onChange={(e) => set("sumaDescuentos", e.target.value === "suma")}>
            <option value="suma">Se suman al descuento de la tarifa: uno detrás de otro</option>
            <option value="sustituye">Sustituyen al descuento de la tarifa</option>
          </select>
        </Campo>
        <div className="campo ancho-6 campo-casilla">
          <label className="casilla" htmlFor="pe_permite">
            <input id="pe_permite" type="checkbox" checked={form.permiteCambiarPrecio} onChange={(e) => set("permiteCambiarPrecio", e.target.checked)} />
            Se puede cambiar el precio en el documento
          </label>
        </div>
        <Campo etiqueta="Lo acordado" id="pe_notas" ancho={6}><textarea id="pe_notas" rows={3} maxLength={1000} value={form.notas} onChange={(e) => set("notas", e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}

function CopiarPrecios({ dueno, onCopiado, onCerrar }: { dueno: DuenoPrecios; onCopiado: (mensaje: string) => void; onCerrar: () => void }) {
  const [de, setDe] = useState<"cliente" | "tipo">(dueno.clienteId ? "cliente" : "tipo");
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [tipoId, setTipoId] = useState("");
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  useEffect(() => {
    api.get<TipoTercero[]>("/tipos-tercero?ambito=Cliente").then((l) => setTipos(Array.isArray(l) ? l : [])).catch(() => setTipos([]));
  }, []);
  async function copiar() {
    if (de === "cliente" ? !cliente : !tipoId) throw new Error(de === "cliente" ? "Elige el cliente." : "Elige el tipo de cliente.");
    const r = await api.post<{ copiados: number; yaTenia: number }>("/precios-especiales/copia", { ...dueno, ...(de === "cliente" ? { deClienteId: cliente!.id } : { deTipoClienteId: tipoId }) });
    const { copiados = 0, yaTenia = 0 } = r ?? {};
    const origen = de === "cliente" ? cliente!.nombre : tipos.find((t) => t.id === tipoId)?.nombre;
    onCopiado(copiados + yaTenia === 0 ? `${origen} no tiene precios especiales que valgan.`
      : `${copiados === 1 ? "Copiado 1 precio" : `Copiados ${copiados} precios`} de ${origen}.${yaTenia ? ` ${yaTenia === 1 ? "Otro se queda" : `Otros ${yaTenia} se quedan`} como estaba${yaTenia === 1 ? "" : "n"}: ya tenía el suyo.` : ""}`);
  }
  return (
    <Modal titulo="Copiar los precios especiales de otro" ancho={620} textoGuardar="Copiar" onGuardar={copiar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Copiar de" id="pc_de" ancho={2}>
          <select id="pc_de" value={de} onChange={(e) => setDe(e.target.value as "cliente" | "tipo")}>
            <option value="cliente">Un cliente</option>
            <option value="tipo">Un tipo de cliente</option>
          </select>
        </Campo>
        {de === "cliente" ? (
          <Campo etiqueta="Cliente" id="pc_cliente" ancho={4}>
            {cliente ? (
              <div className="elegido">
                <span><span className="mono">{cliente.codigo}</span> {cliente.nombre}</span>
                <button type="button" className="enlace" onClick={() => setCliente(null)}>Cambiar</button>
              </div>
            ) : <BuscadorCliente id="pc_cliente" autoFocus onElegir={setCliente} />}
          </Campo>
        ) : (
          <Campo etiqueta="Tipo de cliente" id="pc_tipo" ancho={4}>
            <select id="pc_tipo" value={tipoId} onChange={(e) => setTipoId(e.target.value)}>
              <option value="">Elige tipo</option>
              {tipos.filter((t) => t.id !== dueno.tipoClienteId).map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
            </select>
          </Campo>
        )}
        <p className="nota-campo nota-fila">Se copian los que valen hoy y los que aún no han empezado. Los artículos y familias que ya tengan precio se quedan como están.</p>
      </div>
    </Modal>
  );
}

/** Qué precio le sale a un cliente al comprar una cantidad un día, y por qué. */
function ConsultarPrecio({ clienteId, nombre, onCerrar }: { clienteId: string; nombre: string; onCerrar: () => void }) {
  const [articulo, setArticulo] = useState<Articulo | null>(null);
  const [cuanto, setCuanto] = useState("1");
  const [dia, setDia] = useState(hoyIso());
  const [precio, setPrecio] = useState<PrecioResuelto | null>(null);
  const [error, setError] = useState("");
  const n = numeroDeTexto(cuanto);
  const vale = n !== null && !Number.isNaN(n) && n > 0;
  useEffect(() => {
    setPrecio(null);
    setError("");
    if (!articulo || !vale || !dia) return;
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<PrecioResuelto>(`/tarifas/resolver-precio?productoId=${articulo.id}&clienteId=${clienteId}&cantidad=${n}&fecha=${dia}`)
        .then((p) => vigente && setPrecio(p ?? null)).catch((e: Error) => vigente && setError(e.message));
    }, 200);
    return () => { vigente = false; clearTimeout(espera); };
  }, [articulo, clienteId, n, vale, dia]);
  return (
    <Modal titulo={`Precio para ${nombre}`} ancho={760} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="pq_articulo" ancho={6}>
          {articulo ? (
            <div className="elegido">
              <span><span className="mono">{articulo.referencia}</span> {articulo.nombre}</span>
              <button type="button" className="enlace" onClick={() => setArticulo(null)}>Cambiar</button>
            </div>
          ) : <BuscadorArticulo id="pq_articulo" uso="Venta" autoFocus onElegir={setArticulo} />}
        </Campo>
        <Campo etiqueta={articulo ? `Cantidad (${articulo.unidad})` : "Cantidad"} id="pq_cantidad" ancho={2}>
          <input id="pq_cantidad" className="num" inputMode="decimal" value={cuanto} onChange={(e) => setCuanto(e.target.value)} />
        </Campo>
        <Campo etiqueta="Fecha" id="pq_fecha" ancho={2}><input id="pq_fecha" type="date" value={dia} onChange={(e) => setDia(e.target.value)} /></Campo>
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {articulo && precio && (
        <div className="precio-consultado" role="status">
          <strong>{eurPrecio(precio.precio)}</strong> por {articulo.unidad}, {precioConIva(precio.precioConIva)} con IVA
          {precio.descuentoPorcentaje > 0 && <span className="dato-menor">{eurPrecio(precio.precioSinDescuento)} con un {cantidad(precio.descuentoPorcentaje)} % de descuento</span>}
          <span className="dato-menor">
            {explicaPrecio(precio)}{precio.cantidadDesde > 0 && `, a partir de ${cantidad(precio.cantidadDesde)} ${articulo.unidad}`}.
            {!precio.permiteCambiar && " No se puede cambiar en el documento."}
          </span>
          {precio.faltaCambio && <span className="dato-menor">Hay un precio en {precio.faltaCambio} que no se aplica: ese día no hay tipo de cambio.</span>}
        </div>
      )}
    </Modal>
  );
}
