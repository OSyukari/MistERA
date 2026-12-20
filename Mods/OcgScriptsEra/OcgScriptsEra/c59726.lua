--59726 嫔镇踏龙 (Pinzhen Talong)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_PINZHEN)
	--Alt Xyz Summon (from EX or GY): send 3 Female "Pinzhen" Xyz Monsters you control to GY
	--   -> Xyz Summon (+3 + total mats), inherit ALL copied names (choose 1 primary character)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA+LOCATION_GRAVE)
	e0:SetTarget(s.xyztg)
	e0:SetOperation(s.xyzop)
	c:RegisterEffect(e0)
	--① While has Xyz material: +500 ATK/mat, your "Pinzhen" Xyz S/T-immune, your face-up 99635 indestructible
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetCondition(s.matcon)
	e1:SetValue(function(e,c) return c:GetOverlayCount()*500 end)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_FIELD)
	e1b:SetCode(EFFECT_IMMUNE_EFFECT)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetTargetRange(LOCATION_MZONE,0)
	e1b:SetCondition(s.matcon)
	e1b:SetTarget(function(e,tc) return tc:IsSetCard(SET_PINZHEN) and tc:IsType(TYPE_XYZ) end)
	e1b:SetValue(function(e,te) return te:IsActiveType(TYPE_SPELL+TYPE_TRAP) and te:GetOwnerPlayer()~=e:GetHandlerPlayer() end)
	c:RegisterEffect(e1b)
	local e1c=Effect.CreateEffect(c)
	e1c:SetType(EFFECT_TYPE_FIELD)
	e1c:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1c:SetRange(LOCATION_MZONE)
	e1c:SetTargetRange(LOCATION_SZONE,0)
	e1c:SetCondition(s.matcon)
	e1c:SetTarget(function(e,tc) return tc:IsFaceup() and tc:IsCode(99635) end)
	e1c:SetValue(1)
	c:RegisterEffect(e1c)
	--② HOPT Quick: when any card or effect activates -> negate activation, destroy (if not in GY), +1 mat (+ Xyz mats)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.negcon)
	e2:SetTarget(s.negtg)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
	--③ SOPT Main Phase: +1 mat, +1 counter, take 500 x counters damage, then opt search 1 "Pinzhen" S/T
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_COUNTER+CATEGORY_DAMAGE+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetTarget(s.cnttg)
	e3:SetOperation(s.cntop)
	c:RegisterEffect(e3)
end

function s.matcon(e)
	return e:GetHandler():GetOverlayCount()>0
end
function s.matfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_XYZ) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local sumtype=c:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	if chk==0 then
		if not c:IsCanBeSpecialSummoned(e,sumtype,tp,true,true) then return false end
		local g=Duel.GetMatchingGroup(s.matfilter,tp,LOCATION_MZONE,0,nil)
		if #g<3 then return false end
		if c:IsLocation(LOCATION_EXTRA) then
			return Duel.GetLocationCountFromEx(tp,tp,g,c)>0
		end
		return Duel.GetMZoneCount(tp,g)>0
	end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,3,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local sumtype=c:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	local g=Duel.GetMatchingGroup(s.matfilter,tp,LOCATION_MZONE,0,nil)
	if #g<3 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mg=g:Select(tp,3,3,nil)
	if #mg<3 then return end
	--Choose primary character identity among the 3 materials; inherit ALL copied names
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local primary=mg:Select(tp,1,1,nil):GetFirst()
	local primaryCode=Era.OriginCode(primary)
	local primaryOwner=Era.OriginOwner(primary)
	local allCodes={}
	local totalMats=3
	for mc in aux.Next(mg) do
		totalMats=totalMats+mc:GetOverlayCount()
		for _,code in ipairs(Era.PinzhenCollectCopiedCodes(mc)) do
			allCodes[#allCodes+1]=code
		end
	end
	c:SetMaterial(mg)
	if Duel.SendtoGrave(mg,REASON_EFFECT+REASON_MATERIAL+REASON_XYZ)<3 then return end
	if Duel.SpecialSummon(c,sumtype,tp,tp,true,true,POS_FACEUP)>0 then
		if sumtype==SUMMON_TYPE_XYZ then c:CompleteProcedure() end
		Era.PinzhenApplyStored(c,c,primaryCode,primaryOwner,allCodes)
		Era.AddXyzMaterial(c,tp,totalMats)
		Era.Trigger(c,"summon",c,totalMats,c)
	end
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	return not e:GetHandler():IsStatus(STATUS_BATTLE_DESTROYED) and Duel.IsChainNegatable(ev)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	local rc=re:GetHandler()
	if rc:IsRelateToEffect(re) and not rc:IsLocation(LOCATION_GRAVE) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rc=re:GetHandler()
	local extraMats=(rc and rc:IsLocation(LOCATION_MZONE) and rc:IsType(TYPE_XYZ)) and rc:GetOverlayCount() or 0
	if rc and Era.IsFemale(rc) and Era.IsFemale(c) then
		Era.Trigger(c,"negate",rc,0,c)
	end
	if Duel.NegateActivation(ev) then
		if c:IsRelateToEffect(e) and c:IsFaceup() then
			Era.AddXyzMaterial(c,tp,1+extraMats)
		end
		if rc and rc:IsRelateToEffect(re) and not rc:IsLocation(LOCATION_GRAVE) then
			Duel.Destroy(eg,REASON_EFFECT)
		end
	end
end

function s.thfilter(c)
	return c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.cnttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local ct=e:GetHandler():GetCounter(COUNTER_PINZHEN)+1
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,0,COUNTER_PINZHEN)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,ct*500)
end
function s.cntop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	Era.AddXyzMaterial(c,tp,1)
	c:AddCounter(COUNTER_PINZHEN,1)
	local ct=c:GetCounter(COUNTER_PINZHEN)
	Era.Trigger(c,"activate",c,ct,c)
	Duel.Damage(tp,ct*500,REASON_EFFECT)
	if Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
end
