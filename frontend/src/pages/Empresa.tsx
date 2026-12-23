import { useCallback, useEffect, useRef, useState } from "react";
import { leerImagen } from "../lib/articulos";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface EmpresaDto {
  id: string; nif: string; razonSocial: string; regimenIva: string; moneda: string; pais: string;
  iban: string | null; identificadorAcreedor: string | null; metodoValoracion: string; controlRiesgo: string;
  calle: string; codigoPostal: string; poblacion: string; provincia: string;
  telefono: string | null; web: string | null; emailContacto: string | null;
  colorPrincipal: string | null; textoPie: string | null; logoPng: string | null;
  plan: string; exigirDobleFactor: boolean; grupoId: string; modalidadFacturacion: string; zona?: string;
  riesgoIncluyeServidoSinFacturar?: boolean; riesgoIncluyePedidosSinServir?: boolean;
}

interface AlcanceRiesgo { control: string; servido: boolean; pedidos: boolean }

const POLITICAS_RIESGO: Record<string, string> = {
  Aviso: "Se puede vender por encima del límite; el pedido o la factura avisan de cuánto se supera.",
  Bloqueo: "No se confirma el pedido ni se emite la factura que supere el límite, salvo que lo fuerce un usuario con permiso para vender por encima del límite.",
  ForzarContado: "La factura que supere el límite se emite al contado; al confirmar el pedido se avisa de que se cobrará así.",
};

const MODALIDADES: Record<string, { nombre: string; texto: string }> = {
  NoVerifactu: { nombre: "No VERI*FACTU", texto: "Los registros de facturación, encadenados con su huella, se guardan en Core Evolution. La factura lleva el QR de cotejo de la AEAT, sin la leyenda VERI*FACTU." },
  Verifactu: { nombre: "VERI*FACTU", texto: "Los registros se remiten a la AEAT. La factura lleva el QR de cotejo y la leyenda «Factura verificable en la sede electrónica de la AEAT · VERI*FACTU». El envío automático a la AEAT aún no está activo: elige esta modalidad cuando lo esté." },
  Sii: { nombre: "Acogida al SII", texto: "La empresa lleva sus libros en el SII y queda fuera del reglamento de sistemas de facturación: la factura no lleva QR ni leyenda." },
};

/** El color con el que se empieza al pedir uno propio; se cambia en la paleta. */
const COLOR_INICIAL = "#1d55c0";
const MAXIMO_LOGO = 512 * 1024;

const seccionEstilo = { background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 16, marginBottom: 16 } as const;

export function Empresa() {
  const toast = useToast();
  const [emp, setEmp] = useState<EmpresaDto | null>(null);
  const [error, setError] = useState("");
  // formularios por sección
  const [plantilla, setPlantilla] = useState({ razonSocial: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", telefono: "", web: "", email: "", colorPrincipal: "", textoPie: "" });
  // null = sin tocar; "" = quitarlo; lo demás, el PNG nuevo
  const [logo, setLogo] = useState<string | null>(null);
  const eligeLogo = useRef<HTMLInputElement>(null);
  const [cobro, setCobro] = useState({ iban: "", identificadorAcreedor: "" });
  const [valoracion, setValoracion] = useState("Estandar");
  const [riesgo, setRiesgo] = useState<AlcanceRiesgo>({ control: "Aviso", servido: true, pedidos: true });
  const [plan, setPlan] = useState("Pyme");
  const [dosFactor, setDosFactor] = useState(false);
  const [modalidad, setModalidad] = useState("NoVerifactu");

  const cargar = useCallback(() => {
    api.get<EmpresaDto>("/empresas/actual").then((e) => {
      setEmp(e);
      setLogo(null);
      sesion.ponerZona(e.zona);
      setPlantilla({ razonSocial: e.razonSocial, calle: e.calle, codigoPostal: e.codigoPostal, poblacion: e.poblacion, provincia: e.provincia, telefono: e.telefono ?? "", web: e.web ?? "", email: e.emailContacto ?? "", colorPrincipal: e.colorPrincipal ?? "", textoPie: e.textoPie ?? "" });
      setCobro({ iban: e.iban ?? "", identificadorAcreedor: e.identificadorAcreedor ?? "" });
      setValoracion(e.metodoValoracion); setRiesgo({ control: e.controlRiesgo, servido: e.riesgoIncluyeServidoSinFacturar ?? true, pedidos: e.riesgoIncluyePedidosSinServir ?? true }); setPlan(e.plan); setDosFactor(e.exigirDobleFactor); setModalidad(e.modalidadFacturacion ?? "NoVerifactu");
    }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  async function guardarPlantilla() {
    await api.put("/empresas/actual/plantilla", {
      razonSocial: plantilla.razonSocial.trim(), calle: plantilla.calle.trim(), codigoPostal: plantilla.codigoPostal.trim(),
      poblacion: plantilla.poblacion.trim(), provincia: plantilla.provincia.trim(), telefono: plantilla.telefono.trim() || null,
      web: plantilla.web.trim() || null, email: plantilla.email.trim() || null, colorPrincipal: plantilla.colorPrincipal.trim() || null, textoPie: plantilla.textoPie.trim() || null,
      logoPngBase64: logo,
    }).then(() => { toast("Datos guardados.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  async function elegirLogo(fichero: File | undefined) {
    if (!fichero) return;
    if (fichero.type !== "image/png") { toast("El logotipo tiene que ser una imagen PNG.", "err"); return; }
    if (fichero.size > MAXIMO_LOGO) { toast("El logotipo no puede pasar de 512 KB.", "err"); return; }
    setLogo(await leerImagen(fichero));
  }
  async function guardarCobro() {
    await api.put("/empresas/actual/cobro", { iban: cobro.iban.trim() || null, identificadorAcreedor: cobro.identificadorAcreedor.trim() || null })
      .then(() => { toast("Datos de cobro guardados.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  async function guardarValoracion(v: string) { setValoracion(v); await api.put("/empresas/actual/metodo-valoracion", { metodoValoracion: v }).then(() => toast("Método de valoración actualizado.", "ok")).catch((e: Error) => toast(e.message, "err")); }
  async function guardarRiesgo(cambio: Partial<AlcanceRiesgo>) {
    const antes = riesgo;
    const nuevo = { ...riesgo, ...cambio };
    setRiesgo(nuevo);
    await api.put("/empresas/actual/control-riesgo", { controlRiesgo: nuevo.control, incluirServidoSinFacturar: nuevo.servido, incluirPedidosSinServir: nuevo.pedidos })
      .then(() => toast("Control de riesgo actualizado.", "ok"))
      .catch((e: Error) => { setRiesgo(antes); toast(e.message, "err"); });
  }
  async function guardarModalidad(v: string) { const antes = modalidad; setModalidad(v); await api.put("/empresas/actual/modalidad-facturacion", { modalidadFacturacion: v }).then(() => toast(`Modalidad de facturación: ${MODALIDADES[v]?.nombre ?? v}.`, "ok")).catch((e: Error) => { setModalidad(antes); toast(e.message, "err"); }); }
  async function guardarPlan(v: string) { setPlan(v); await api.put("/empresas/actual/plan", { plan: v }).then(() => toast("Plan actualizado.", "ok")).catch((e: Error) => toast(e.message, "err")); }
  async function guardar2FA(v: boolean) { setDosFactor(v); await api.put("/empresas/actual/exigir-2fa", { exigir: v }).then(() => toast("Seguridad actualizada.", "ok")).catch((e: Error) => toast(e.message, "err")); }

  if (error) return <div><h1>Empresa</h1><p style={{ color: "var(--neg)" }}>{error}</p></div>;
  if (!emp) return <div><h1>Empresa</h1><p className="muted">Cargando…</p></div>;

  const logoActual = logo ?? (emp.logoPng ? `data:image/png;base64,${emp.logoPng}` : "");

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Empresa</h1>

      <div style={seccionEstilo}>
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: 8 }}>
          <div><strong style={{ fontSize: 18 }}>{emp.razonSocial}</strong><div className="muted">NIF {emp.nif} · {emp.regimenIva} · {emp.moneda} · {emp.pais}</div></div>
          <span className="pill">Plan {emp.plan}</span>
        </div>
      </div>

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Datos y plantilla de documento</h2>
      <div style={seccionEstilo}>
        <label htmlFor="em_razon">Razón social</label>
        <input id="em_razon" value={plantilla.razonSocial} onChange={(e) => setPlantilla({ ...plantilla, razonSocial: e.target.value })} />
        <label htmlFor="em_calle">Dirección</label>
        <input id="em_calle" value={plantilla.calle} onChange={(e) => setPlantilla({ ...plantilla, calle: e.target.value })} />
        <div style={{ display: "grid", gridTemplateColumns: "1fr 2fr 1fr", gap: 12 }}>
          <div><label htmlFor="em_cp">C. P.</label><input id="em_cp" value={plantilla.codigoPostal} onChange={(e) => setPlantilla({ ...plantilla, codigoPostal: e.target.value })} /></div>
          <div><label htmlFor="em_pob">Población</label><input id="em_pob" value={plantilla.poblacion} onChange={(e) => setPlantilla({ ...plantilla, poblacion: e.target.value })} /></div>
          <div><label htmlFor="em_prov">Provincia</label><input id="em_prov" value={plantilla.provincia} onChange={(e) => setPlantilla({ ...plantilla, provincia: e.target.value })} /></div>
        </div>
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
          <div><label htmlFor="em_tel">Teléfono</label><input id="em_tel" value={plantilla.telefono} onChange={(e) => setPlantilla({ ...plantilla, telefono: e.target.value })} /></div>
          <div><label htmlFor="em_web">Web</label><input id="em_web" value={plantilla.web} onChange={(e) => setPlantilla({ ...plantilla, web: e.target.value })} /></div>
          <div><label htmlFor="em_email">Email</label><input id="em_email" value={plantilla.email} onChange={(e) => setPlantilla({ ...plantilla, email: e.target.value })} /></div>
        </div>
        <label htmlFor="em_pie">Texto de pie de documento</label>
        <input id="em_pie" value={plantilla.textoPie} onChange={(e) => setPlantilla({ ...plantilla, textoPie: e.target.value })} />
        <div className="marca-impresos">
          <div>
            <label className="casilla" htmlFor="em_con_color">
              <input id="em_con_color" type="checkbox" checked={plantilla.colorPrincipal !== ""} onChange={(e) => setPlantilla({ ...plantilla, colorPrincipal: e.target.checked ? COLOR_INICIAL : "" })} />
              Imprimir con el color de la empresa
            </label>
            {plantilla.colorPrincipal !== "" && <input id="em_color" type="color" aria-label="Color de la empresa" value={plantilla.colorPrincipal} onChange={(e) => setPlantilla({ ...plantilla, colorPrincipal: e.target.value })} />}
            <p>{plantilla.colorPrincipal ? "Sale en el nombre de la empresa, el número del documento, las rayas principales y el total. Lo demás, en negro y grises." : "Los documentos salen en negro y grises."}</p>
          </div>
          <div>
            <span className="rotulo">Logotipo</span>
            {logoActual !== "" && <img src={logoActual} alt="Logotipo de la empresa" />}
            <div className="botones">
              <button type="button" className="btn small secondary" onClick={() => eligeLogo.current?.click()}>{logoActual === "" ? "Elegir logotipo" : "Cambiar logotipo"}</button>
              {logoActual !== "" && <button type="button" className="btn small secondary" onClick={() => setLogo("")}>Quitar</button>}
              <input ref={eligeLogo} type="file" accept="image/png" aria-label="Archivo del logotipo" hidden onChange={(e) => { void elegirLogo(e.target.files?.[0]); e.target.value = ""; }} />
            </div>
            <p>PNG de 512 KB como mucho. Encabeza todos los documentos.</p>
          </div>
        </div>
        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 12 }}><button className="btn" onClick={guardarPlantilla}>Guardar datos</button></div>
      </div>

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Cobros SEPA</h2>
      <div style={seccionEstilo}>
        <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
          <div><label htmlFor="em_iban">IBAN de la empresa</label><input id="em_iban" value={cobro.iban} onChange={(e) => setCobro({ ...cobro, iban: e.target.value })} /></div>
          <div><label htmlFor="em_acr">Identificador de acreedor</label><input id="em_acr" value={cobro.identificadorAcreedor} onChange={(e) => setCobro({ ...cobro, identificadorAcreedor: e.target.value })} /></div>
        </div>
        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 12 }}><button className="btn secondary" onClick={guardarCobro}>Guardar cobros</button></div>
      </div>

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Sistema de facturación (VERI*FACTU)</h2>
      <div style={seccionEstilo}>
        <label htmlFor="em_modalidad">Modalidad</label>
        <select id="em_modalidad" value={modalidad} onChange={(e) => guardarModalidad(e.target.value)} style={{ maxWidth: 300 }}>
          {Object.entries(MODALIDADES).map(([k, m]) => <option key={k} value={k}>{m.nombre}</option>)}
        </select>
        <p style={{ margin: "10px 0 0" }}>{MODALIDADES[modalidad]?.texto}</p>
      </div>

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Riesgo de clientes</h2>
      <div style={seccionEstilo}>
        <label htmlFor="em_riesgo">Al superar el límite de riesgo</label>
        <select id="em_riesgo" value={riesgo.control} onChange={(e) => guardarRiesgo({ control: e.target.value })} style={{ maxWidth: 300 }}>
          <option value="Aviso">Solo aviso</option><option value="Bloqueo">Bloquear</option><option value="ForzarContado">Forzar contado</option>
        </select>
        <p style={{ margin: "10px 0 4px" }}>{POLITICAS_RIESGO[riesgo.control]}</p>
        <label className="casilla" htmlFor="em_riesgo_servido">
          <input id="em_riesgo_servido" type="checkbox" checked={riesgo.servido} onChange={(e) => guardarRiesgo({ servido: e.target.checked })} />
          Sumar al riesgo lo servido sin facturar (albaranes pendientes de factura)
        </label>
        <label className="casilla" htmlFor="em_riesgo_pedidos">
          <input id="em_riesgo_pedidos" type="checkbox" checked={riesgo.pedidos} onChange={(e) => guardarRiesgo({ pedidos: e.target.checked })} />
          Sumar al riesgo los pedidos confirmados aún sin servir
        </label>
      </div>

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Preferencias</h2>
      <div style={seccionEstilo}>
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
          <div>
            <label htmlFor="em_val">Valoración de inventario</label>
            <select id="em_val" value={valoracion} onChange={(e) => guardarValoracion(e.target.value)}>
              <option value="Estandar">Precio estándar</option><option value="UltimaCompra">Última compra</option><option value="Pmp">PMP (medio)</option><option value="Fifo">FIFO</option>
            </select>
          </div>
          <div>
            <label htmlFor="em_plan">Plan de suscripción</label>
            <select id="em_plan" value={plan} onChange={(e) => guardarPlan(e.target.value)}>
              <option value="Autonomo">Autónomo</option><option value="Pyme">Pyme</option><option value="Empresa">Empresa</option>
            </select>
          </div>
        </div>
        <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
          <input type="checkbox" checked={dosFactor} onChange={(e) => guardar2FA(e.target.checked)} /> Exigir doble factor de autenticación (2FA) a todos los usuarios
        </label>
      </div>
    </div>
  );
}
