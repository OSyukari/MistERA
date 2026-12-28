--赫の聖徒隷エクレシア (Ecclesia, the Crimson Saint-Slave)
function c39630.initial_effect(c)
	--① Main Phase (HOPT), in hand/GY: banish face-down 1 "Fallen of Albaz" from your Deck or either GY; SS this card
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e1:SetCountLimit(1,39630)
	e1:SetTarget(c39630.sptg)
	e1:SetOperation(c39630.spop)
	c:RegisterEffect(e1)
	--② On Normal/Special Summon (HOPT): SS 1 "Aluber" from Deck, equip this to it (destruction replacement), Fusion-only Extra lock
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,39630+200000000)
	e2:SetTarget(c39630.eqtg)
	e2:SetOperation(c39630.eqop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Either Main Phase (Quick Effect, HOPT), while in S/T Zone: Fusion Summon Lv8+ Fusion using Deck/Extra/field, 1st material = equipped monster
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1,39630+201000000)
	e3:SetCondition(c39630.fuscon)
	e3:SetTarget(c39630.fustg)
	e3:SetOperation(c39630.fusop)
	c:RegisterEffect(e3)
	-- Approved Branded decision: keep initial equip trigger AND also run JP CARD_REACTION_EFFECT on Battle/Main2/End Phase entry while equipped.
	for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
		local reaction=Effect.CreateEffect(c)
		reaction:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		reaction:SetCode(EVENT_PHASE_START+phase)
		reaction:SetRange(LOCATION_SZONE)
		reaction:SetOperation(function(e) Era.EcclesiaReaction(e:GetHandler()) end)
		c:RegisterEffect(reaction)
	end
end
function c39630.albazfilter(c)
	return c:IsCode(68468459) and c:IsAbleToRemove(tp,POS_FACEDOWN)
end
function c39630.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.IsExistingMatchingCard(function(tc) return tc:IsCode(68468459) and tc:IsAbleToRemove(tp,POS_FACEDOWN) end,tp,LOCATION_DECK+LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,PLAYER_ALL,LOCATION_DECK+LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39630.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(function(tc) return tc:IsCode(68468459) and tc:IsAbleToRemove(tp,POS_FACEDOWN) end),tp,LOCATION_DECK+LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil)
	if #g>0 and Duel.Remove(g,POS_FACEDOWN,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c39630.aluberfilter(c,e,tp)
	return Era.IsAluber(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39630.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c39630.aluberfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function c39630.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,c39630.aluberfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
		local tc=g:GetFirst()
		if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
			if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_MZONE) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
				if Duel.Equip(tp,c,tc) then
					local e1=Effect.CreateEffect(tc)
					e1:SetType(EFFECT_TYPE_SINGLE)
					e1:SetCode(EFFECT_EQUIP_LIMIT)
					e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
					e1:SetReset(RESET_EVENT+RESETS_STANDARD)
					e1:SetValue(function(e,ec) return ec==e:GetOwner() end)
					c:RegisterEffect(e1)
					local e2=Effect.CreateEffect(c)
					e2:SetType(EFFECT_TYPE_EQUIP)
					e2:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
					e2:SetCode(EFFECT_DESTROY_SUBSTITUTE)
					e2:SetReset(RESET_EVENT+RESETS_STANDARD)
					e2:SetValue(1)
					c:RegisterEffect(e2)
					Era.Trigger(c,"equip",tc,0,c)
				end
			end
		end
	end
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e3:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e3:SetTargetRange(1,0)
	e3:SetTarget(function(e,sc) return sc:IsLocation(LOCATION_EXTRA) and not sc:IsType(TYPE_FUSION) end)
	e3:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e3,tp)
end
function c39630.fuscon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	local ec=e:GetHandler():GetEquipTarget()
	return ec~=nil and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
end
function c39630.matfilter(c,e)
	return c:IsType(TYPE_MONSTER) and c:IsCanBeFusionMaterial() and c:IsAbleToGrave() and (not e or not c:IsImmuneToEffect(e))
end
function c39630.fusfilter(c,e,tp,m,gc,chkf)
	return c:IsType(TYPE_FUSION) and c:IsLevelAbove(8)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and c:CheckFusionMaterial(m,gc,chkf)
end
function c39630.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	local ec=e:GetHandler():GetEquipTarget()
	if chk==0 then
		if not ec or not ec:IsCanBeFusionMaterial() then return false end
		local chkf=tp
		local mg=Duel.GetMatchingGroup(c39630.matfilter,tp,LOCATION_MZONE+LOCATION_DECK+LOCATION_EXTRA,0,nil)
		return Duel.IsExistingMatchingCard(c39630.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg,ec,chkf)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c39630.fusop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if not c:IsRelateToEffect(e) or not ec or ec:IsImmuneToEffect(e) then return end
	local chkf=tp
	local mg=Duel.GetMatchingGroup(c39630.matfilter,tp,LOCATION_MZONE+LOCATION_DECK+LOCATION_EXTRA,0,nil,e)
	local sg=Duel.GetMatchingGroup(c39630.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg,ec,chkf)
	if #sg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=sg:Select(tp,1,1,nil):GetFirst()
	local mat=Duel.SelectFusionMaterial(tp,tc,mg,ec,chkf)
	tc:SetMaterial(mat)
	Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
	end
end
