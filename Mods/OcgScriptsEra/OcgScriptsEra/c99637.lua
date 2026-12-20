--99637 嫔镇龙和 (Pinzhen Dragon-Harmony)
local s,id=GetID()
function s.initial_effect(c)
	--Can be activated the turn it was Set while you control face-up "Pinzhen Pot" (99635)
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
	es:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	es:SetCondition(function(e) return Era.PinzhenHasFaceupPot(e:GetHandlerPlayer()) end)
	c:RegisterEffect(es)
	--① HOPT: when a monster(s) is Special Summoned while you control a "Pinzhen" Xyz Monster -> target 1 card on field & destroy it
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.descon)
	e1:SetTarget(s.destg)
	e1:SetOperation(s.desop)
	c:RegisterEffect(e1)
	--② HOPT Quick from GY: banish self -> Xyz Summon 59726 from EX/GY using 2 Female "Pinzhen" Xyz Monsters
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.xyztg)
	e2:SetOperation(s.xyzop)
	c:RegisterEffect(e2)
end

function s.xyzconfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_XYZ)
end
function s.descon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.xyzconfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsOnField() and chkc~=c end
	if chk==0 then return Duel.IsExistingTarget(nil,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,nil,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,c)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then
		Duel.Destroy(tc,REASON_EFFECT)
	end
end

function s.matfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_XYZ) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function s.talongfilter(c,e,tp,mg)
	local sumtype=c:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	if not (c:IsCode(59726) and c:IsCanBeSpecialSummoned(e,sumtype,tp,true,true)) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,mg,c)>0
	end
	return Duel.GetMZoneCount(tp,mg)>0
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local g=Duel.GetMatchingGroup(s.matfilter,tp,LOCATION_MZONE,0,nil)
		return #g>=2 and Duel.IsExistingMatchingCard(s.talongfilter,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,nil,e,tp,g)
	end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,2,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.matfilter,tp,LOCATION_MZONE,0,nil)
	if #g<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mg=g:Select(tp,2,2,nil)
	if #mg<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.talongfilter),tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,1,nil,e,tp,mg):GetFirst()
	if not sc then return end
	--Choose primary character identity among the 2 materials; inherit ALL copied names
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local primary=mg:Select(tp,1,1,nil):GetFirst()
	local primaryCode=Era.OriginCode(primary)
	local primaryOwner=Era.OriginOwner(primary)
	local allCodes={}
	local totalMats=2
	for mc in aux.Next(mg) do
		totalMats=totalMats+mc:GetOverlayCount()
		for _,code in ipairs(Era.PinzhenCollectCopiedCodes(mc)) do
			allCodes[#allCodes+1]=code
		end
	end
	local sumtype=sc:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	sc:SetMaterial(mg)
	if Duel.SendtoGrave(mg,REASON_EFFECT+REASON_MATERIAL+REASON_XYZ)<2 then return end
	if Duel.SpecialSummon(sc,sumtype,tp,tp,true,true,POS_FACEUP)>0 then
		if sumtype==SUMMON_TYPE_XYZ then sc:CompleteProcedure() end
		Era.PinzhenApplyStored(sc,c,primaryCode,primaryOwner,allCodes)
		Era.AddXyzMaterial(sc,tp,totalMats)
		Era.Trigger(c,"graveactivate",sc,totalMats,c)
	end
end
