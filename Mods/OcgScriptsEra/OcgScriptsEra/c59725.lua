--59725 嫔镇僵尸 (Pinzhen Jiangshi)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Alt Xyz Summon (from EX or GY): send 1 non-Zombie Female "Pinzhen" monster you control to GY -> Xyz Summon (+1 mat, copy name/character)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA+LOCATION_GRAVE)
	e0:SetTarget(s.xyztg)
	e0:SetOperation(s.xyzop)
	c:RegisterEffect(e0)
	--① ATK +500 per Xyz material
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(function(e,c) return c:GetOverlayCount()*500 end)
	c:RegisterEffect(e1)
	--② SOPT Main Phase: destroy 1 other own monster (HOPT may target opp monster) -> +1 mat (+ destroyed Xyz's mats)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
end

function s.matfilter(c,tp,sc)
	if not (c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and Era.PinzhenIsNonZombieFemale(c) and c:IsAbleToGrave()) then
		return false
	end
	if sc:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
	end
	return Duel.GetMZoneCount(tp,c)>0
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local sumtype=c:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	if chk==0 then return c:IsCanBeSpecialSummoned(e,sumtype,tp,true,true)
		and Duel.IsExistingMatchingCard(s.matfilter,tp,LOCATION_MZONE,0,1,nil,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local sumtype=c:IsLocation(LOCATION_EXTRA) and SUMMON_TYPE_XYZ or 0
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mat=Duel.SelectMatchingCard(tp,s.matfilter,tp,LOCATION_MZONE,0,1,1,nil,tp,c):GetFirst()
	if not mat then return end
	local copyCode=Era.OriginCode(mat)
	local copyOwner=Era.OriginOwner(mat)
	local extra=Era.PinzhenCollectCopiedCodes(mat)
	c:SetMaterial(Group.FromCards(mat))
	if Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_XYZ)==0 then return end
	if Duel.SpecialSummon(c,sumtype,tp,tp,true,true,POS_FACEUP)>0 then
		if sumtype==SUMMON_TYPE_XYZ then c:CompleteProcedure() end
		Era.PinzhenApplyStored(c,c,copyCode,copyOwner,extra)
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"summon",c,1,c)
	end
end

function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	local allowOpp=Duel.GetFlagEffect(tp,id+100000)==0
	local oppLoc=allowOpp and LOCATION_MZONE or 0
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc~=c and (chkc:IsControler(tp) or allowOpp) end
	if chk==0 then return Duel.IsExistingTarget(nil,tp,LOCATION_MZONE,oppLoc,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,nil,tp,LOCATION_MZONE,oppLoc,1,1,c)
	if g:GetFirst():IsControler(1-tp) then
		Duel.RegisterFlagEffect(tp,id+100000,RESET_PHASE+PHASE_END,0,1)
	end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e)) then return end
	local extraMats=tc:IsType(TYPE_XYZ) and tc:GetOverlayCount() or 0
	local isFemale=Era.IsFemale(tc)
	local selfFemale=Era.IsFemale(c)
	if isFemale and selfFemale then
		Era.Trigger(c,"activate",tc,0,c)
	end
	if Duel.Destroy(tc,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1+extraMats)
	end
end
