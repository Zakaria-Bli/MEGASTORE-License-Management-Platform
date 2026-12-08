"use strict";
const byId = id => document.getElementById(id);
const statusLine = byId("status");
let staffKey = "";
let products = [];
let canIssue = false;

window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
byId("lock").onclick = () => location.reload();

async function registry(path, key, body) {
  const response = await fetch("/registry/" + path, {
    method: body ? "POST" : "GET",
    headers: { "X-Registry-Key": key, ...(body && { "Content-Type": "application/json" }) },
    body: body && JSON.stringify(body), cache: "no-store", redirect: "error"
  });
  if (response.status === 401) throw new Error("Staff key rejected.");
  const data = await response.json().catch(() => null);
  if (!response.ok) {
    if (response.status === 404 && path === "bench/entitlements")
      throw new Error("Bench issuer unavailable. Start the API with the issuer Compose overlay.");
    throw new Error(typeof data === "string" ? data : data?.detail || "Registry request failed (" + response.status + ").");
  }
  return data;
}

function submit(id, action) {
  byId(id).onsubmit = async event => {
    event.preventDefault();
    const form = event.currentTarget;
    const button = form.querySelector("button");
    button.disabled = true;
    statusLine.textContent = "";
    try { await action(form); }
    catch (error) { statusLine.textContent = error.message; }
    finally { button.disabled = false; }
  };
}

submit("unlock", async () => {
  const key = byId("key").value;
  const access = await registry("access", key);
  const canEnroll = ["operator", "inventory"].includes(access.role);
  canIssue = ["operator", "licensing"].includes(access.role);
  const [models, catalog] = await Promise.all([
    canEnroll ? registry("equipment-models", key) : [],
    canIssue ? registry("products", key) : []
  ]);
  byId("enrollment").hidden = !canEnroll;
  products = catalog;
  staffKey = key;
  byId("key").value = "";
  for (const model of models) byId("models").add(new Option(model.name + " (" + model.id + ")", model.id));
  byId("workspace").hidden = false;
  byId("lock").hidden = false;
  byId("access").hidden = true;
  if (access.role === "support") statusLine.textContent = "Support access: equipment lookup only.";
  else if (canEnroll && !models.length) statusLine.textContent = "Register an equipment model in the catalog before enrolling a unit.";
  byId("search").elements.serialNumber.focus();
});

function showUnits(units) {
  const results = byId("results");
  results.replaceChildren();
  if (!units.length) results.textContent = "No unit found with that serial number.";
  for (const unit of units) {
    const list = document.createElement("dl");
    for (const [label, value] of [["Model", unit.equipmentModelId], ["Serial", unit.serialNumber],
      ["Supply reference", unit.supplyReference], ["Identity scheme", unit.identityScheme ?? "Unspecified"],
      ["Unit ID", unit.id]]) {
      const term = document.createElement("dt");
      const field = document.createElement("dd");
      term.textContent = label;
      field.textContent = value;
      list.append(term, field);
    }
    results.append(list);
    if (canIssue) results.append(grantForm(unit));
  }
}

submit("search", async form => {
  byId("results").replaceChildren();
  const query = new URLSearchParams({ serialNumber: form.elements.serialNumber.value });
  showUnits(await registry("units?" + query, staffKey));
});
submit("enroll", async form => {
  const body = Object.fromEntries(new FormData(form));
  if (!body.identityScheme) delete body.identityScheme;
  const unit = await registry("units", staffKey, body);
  byId("search").elements.serialNumber.value = unit.serialNumber;
  showUnits([unit]);
  form.reset();
  statusLine.textContent = "Equipment enrolled.";
});

function grantForm(unit) {
  const form = document.createElement("form");
  const label = document.createElement("label");
  label.textContent = "Software product";
  const select = document.createElement("select");
  for (const product of products) select.add(new Option(product.name + " (" + product.id + ")", product.id));
  label.append(select);
  const issue = document.createElement("button");
  issue.textContent = "Issue one-hour bench grant";
  issue.disabled = !products.length;
  const message = document.createElement("output");
  if (!products.length) message.textContent = "Register a software product to issue a grant.";
  const download = document.createElement("a");
  download.download = "grant.jwt";
  download.textContent = "Download grant.jwt";
  download.hidden = true;
  const clearGrant = () => {
    download.hidden = true;
    download.removeAttribute("href");
    message.textContent = "";
  };
  select.onchange = clearGrant;
  form.append(label, issue, message, download);
  form.onsubmit = async event => {
    event.preventDefault();
    if (issue.disabled) return;
    issue.disabled = select.disabled = true;
    clearGrant();
    const productId = select.value;
    const slot = "megastore.bench.request." + unit.id + "." + productId;
    try {
      // Keep only the idempotency key across reloads in this tab.
      const requestId = sessionStorage.getItem(slot) || crypto.randomUUID();
      sessionStorage.setItem(slot, requestId);
      const entitlement = await registry("bench/entitlements", staffKey, { unitId: unit.id, productId });
      const grant = await registry("bench/grants", staffKey, { entitlementId: entitlement.id, requestId });
      if (!grant?.token || grant.requestId !== requestId || grant.entitlementId !== entitlement.id)
        throw new Error("Unexpected issuer response. Retry this request.");
      // If the operator has searched again, let the next attempt recover this same grant.
      if (!form.isConnected) return;
      download.href = "data:application/octet-stream," + encodeURIComponent(grant.token);
      download.hidden = false;
      message.textContent = "Grant " + grant.id + ", revision " + grant.revision + ".";
      sessionStorage.removeItem(slot);
    } catch (error) {
      message.textContent = error.message;
    } finally {
      issue.disabled = select.disabled = false;
    }
  };
  return form;
}
