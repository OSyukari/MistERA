--59727 嫔镇旱魃 (Pinzhen Hanba)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Alt Xyz Summon (from EX): send 1 "Pinzhen Jiangshi" (59725) with 3+ Xyz materials you control to GY
	--   -> Xyz Summon (+1 + its mats), inherit copied name(s) & character identity
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetTarget(s.xyztg)
	e0:SetOperation(s.xyzop)
	c:RegisterEffect(e0)
	--① While has Xyz material: +500 ATK/mat and unaffected by monster effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetCondition(s.matcon)
	e1:SetValue(function(e,c) return c:GetOverlayCount()*500 end)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE)
	e1b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetCode(EFFECT_IMMUNE_EFFECT)
	e1b:SetCondition(s.matcon)
	e1b:SetValue(function(e,te) return te:IsActiveType(TYPE_MONSTER) and te:GetOwner()~=e:GetOwner() end)
	c:RegisterEffect(e1b)
	--② SOPT Quick: destroy 1 other own card (HOPT may target opp card) -> +1 mat (+ destroyed Xyz's mats)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
	--③ Mandatory each End Phase: +1 Xyz material & take 500 damage
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_DAMAGE)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetTarget(s.endtg)
	e3:SetOperation(s.endop)
	c:RegisterEffect(e3)
end

function s.matcon(e)
	return e:GetHandler():GetOverlayCount()>0
end
function s.matfilter(c,tp,sc)
	return c:IsFaceup() and Era.PinzhenHasCode(c,59725) and c:GetOverlayCount()>=3 and c:IsAbleToGrave()
		and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
		and Duel.IsExistingMatchingCard(s.matfilter,tp,LOCATION_MZONE,0,1,nil,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mat=Duel.SelectMatchingCard(tp,s.matfilter,tp,LOCATION_MZONE,0,1,1,nil,tp,c):GetFirst()
	if not mat then return end
	local mats=1+mat:GetOverlayCount()
	local copyCode=Era.OriginCode(mat)
	local copyOwner=Era.OriginOwner(mat)
	local extra=Era.PinzhenCollectCopiedCodes(mat)
	c:SetMaterial(Group.FromCards(mat))
	if Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_XYZ)==0 then return end
	if Duel.SpecialSummon(c,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP)>0 then
		c:CompleteProcedure()
		Era.PinzhenApplyStored(c,c,copyCode,copyOwner,extra)
		Era.AddXyzMaterial(c,tp,mats)
		Era.Trigger(c,"summon",c,mats,c)
	end
end

function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	local allowOpp=Duel.GetFlagEffect(tp,id+100000)==0
	local oppLoc=allowOpp and LOCATION_ONFIELD or 0
	if chkc then return chkc:IsOnField() and chkc~=c and (chkc:IsControler(tp) or allowOpp) end
	if chk==0 then return Duel.IsExistingTarget(nil,tp,LOCATION_ONFIELD,oppLoc,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,nil,tp,LOCATION_ONFIELD,oppLoc,1,1,c)
	if g:GetFirst():IsControler(1-tp) then
		Duel.RegisterFlagEffect(tp,id+100000,RESET_PHASE+PHASE_END,0,1)
	end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e)) then return end
	local extraMats=(tc:IsLocation(LOCATION_MZONE) and tc:IsType(TYPE_XYZ)) and tc:GetOverlayCount() or 0
	if Era.IsFemale(tc) and Era.IsFemale(c) then
		Era.Trigger(c,"activate",tc,0,c)
	end
	if Duel.Destroy(tc,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1+extraMats)
	end
end

function s.endtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,500)
end
function s.endop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"turnend",c,c:GetOverlayCount(),c)
	end
	Duel.Damage(tp,500,REASON_EFFECT)
end
