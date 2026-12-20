-- Finale: Destroyer
local s,G=c85905,Era.Gehenna
function s.initial_effect(c)
	G.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_DESTROYED,nil,CATEGORY_SPECIAL_SUMMON,
		nil,nil,s.target,s.summon,EFFECT_FLAG_DAMAGE_STEP)
	G.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,nil,nil,s.cost,s.settg,s.set,nil,EFFECT_COUNT_CODE_DUEL)
end
function s.material(c,tp,xyz)
	return c:IsFaceup() and c:IsSetCard(Era.SET_GEHENNA) and c:IsCanBeXyzMaterial(xyz)
		and Duel.GetLocationCountFromEx(tp,tp,c,xyz)>0
end
function s.hina(c,e,tp)
	return c:IsCode(6034) and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,false,false)
		and Duel.IsExistingMatchingCard(s.material,tp,LOCATION_MZONE,0,1,nil,tp,c)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.hina,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.summon(e,tp)
	local xyz=Duel.GetFirstMatchingCard(s.hina,tp,LOCATION_EXTRA,0,nil,e,tp)
	if not xyz then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local mat=Duel.SelectMatchingCard(tp,s.material,tp,LOCATION_MZONE,0,1,1,nil,tp,xyz)
	local overlays=mat:GetFirst():GetOverlayGroup()
	if #overlays>0 then Duel.SendtoGrave(overlays,REASON_RULE) end
	xyz:SetMaterial(mat)
	Duel.Overlay(xyz,mat)
	if Duel.SpecialSummon(xyz,SUMMON_TYPE_XYZ,tp,tp,false,false,POS_FACEUP)==0 then return end
	xyz:CompleteProcedure()
	G.endPhase(xyz,tp,true)
	if Duel.GetTurnPlayer()~=tp and Duel.IsExistingMatchingCard(nil,tp,0,LOCATION_ONFIELD,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(85905,1)) then
		Duel.BreakEffect()
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local g=Duel.SelectMatchingCard(tp,nil,tp,0,LOCATION_ONFIELD,1,1,nil)
		if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
	end
end
function s.filter(c)
	return c:IsSetCard(Era.SET_GEHENNA) and c:IsAbleToDeckOrExtraAsCost()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE,0,5,e:GetHandler()) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_GRAVE,0,5,5,e:GetHandler())
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and e:GetHandler():IsSSetable() end
end
function s.set(e,tp)
	if e:GetHandler():IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then Duel.SSet(tp,e:GetHandler()) end
end
