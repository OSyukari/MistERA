--79650 ガラスのドレス (Glass Dress)
local s,id=GetID()
function s.initial_effect(c)
	--Equip to a female monster you control
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_EQUIP)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_CONTINUOUS_TARGET)
	e0:SetTarget(s.eqtg)
	e0:SetOperation(s.eqop)
	c:RegisterEffect(e0)
	local e0b=Effect.CreateEffect(c)
	e0b:SetType(EFFECT_TYPE_SINGLE)
	e0b:SetCode(EFFECT_EQUIP_LIMIT)
	e0b:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e0b:SetValue(function(e,tc) return tc:IsControler(e:GetHandlerPlayer()) and s.eqfilter(tc) end)
	c:RegisterEffect(e0b)
	--① Equipped monster gains 1000 ATK
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(1000)
	c:RegisterEffect(e1)
	--② Mandatory when equipped monster is targeted for an attack: negate attack, destroy self, change monster to Defense Position & negate its effects
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_DESTROY+CATEGORY_POSITION+CATEGORY_DISABLE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_BE_BATTLE_TARGET)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCondition(s.shcon)
	e2:SetOperation(s.shop)
	c:RegisterEffect(e2)
end

function s.eqfilter(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_MZONE) and s.eqfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.eqfilter,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.eqfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if e:GetHandler():IsRelateToEffect(e) and tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then
		if Duel.Equip(tp,e:GetHandler(),tc) then
			Era.Trigger(e:GetHandler(),"glass_dress",tc,0,e:GetHandler())
		end
	end
end

function s.shcon(e,tp,eg,ep,ev,re,r,rp)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and Duel.GetAttackTarget()==ec
end
function s.shop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	Duel.NegateAttack()
	local shattered=false
	if c:IsRelateToEffect(e) then
		shattered=Duel.Destroy(c,REASON_EFFECT)>0
	end
	if ec and ec:IsFaceup() and ec:IsLocation(LOCATION_MZONE) then
		if ec:IsCanChangePosition() then
			Duel.ChangePosition(ec,POS_FACEUP_DEFENSE)
		end
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		ec:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		ec:RegisterEffect(e2)
		if shattered then
			Era.GrantTouch(ec)
			Era.SetStatus(ec,ERA_FLAG_NAKED)
		end
		Era.Trigger(c,"glass_dress",ec,1,c)
	end
end
