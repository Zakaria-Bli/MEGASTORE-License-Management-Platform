# ADR 002 · Enroll an observed identity against the supply record

Status · Proposed, pending validation for each equipment family

Units from several distributors can share a manufacturer and model. MEGASTORE's supply record establishes eligibility. During commissioning, reconcile the physical label with a live equipment identity and retain both with the identity scheme.

Select an identity scheme for each supported equipment family. Verify that two distinct units return distinct values, each unit retains its value across restarts, and any difference from the physical label is documented. A controller swap may require re-enrollment. If identifiers are unavailable or collide, hold enrollment for investigation. Stronger authenticity requires vendor-backed device credentials or another verified hardware identity.
