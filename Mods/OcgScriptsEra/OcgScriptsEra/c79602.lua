--79602 淫魔のくちづけ (Kiss of the Succubus)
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
	--① Equipped monster loses 700 ATK and cannot be destroyed by battle
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(-700)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	--② When equipped monster battles a female monster (or attacks a female opponent directly): arouse both
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_ATTACK_ANNOUNCE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCondition(s.arcon)
	e3:SetOperation(s.arop)
	c:RegisterEffect(e3)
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
		Duel.Equip(tp,e:GetHandler(),tc)
	end
end

function s.arcon(e,tp,eg,ep,ev,re,r,rp)
	local ec=e:GetHandler():GetEquipTarget()
	if not ec or Duel.GetAttacker()~=ec then return false end
	local bc=Duel.GetAttackTarget()
	if bc then return bc:IsFaceup() and Era.IsFemale(bc) end
	return Era.IsFemaleOpponentDuelist(tp)
end
function s.arop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if not (ec and ec:IsFaceup()) then return end
	Era.SetAroused(ec,c,nil,false,ec)
	local bc=Duel.GetAttackTarget()
	if bc and bc:IsFaceup() and bc:IsRelateToBattle() then
		Era.SetAroused(bc,c,nil,false,ec)
	end
	Era.Trigger(c,"kiss",bc,0,ec)
end
