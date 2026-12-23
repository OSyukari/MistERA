--79600 堕呪なる球体 -アンホーリー・ビーズ- (Corrupted Orbs - Unholy Beads)
local s,id=GetID()
function s.initial_effect(c)
	--Equip to a face-up female monster on either field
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
	e0b:SetValue(function(e,tc) return s.eqfilter(tc) end)
	c:RegisterEffect(e0b)
	--① Equipped monster cannot attack
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_CANNOT_ATTACK)
	c:RegisterEffect(e1)
	--②③ Whenever opponent activates a card/effect: equipped monster loses 700 ATK; if its ATK becomes 0, destroy it and inflict its original ATK as damage to its controller
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_SOLVED)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCondition(s.bdcon)
	e2:SetOperation(s.bdop)
	c:RegisterEffect(e2)
end

function s.eqfilter(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.eqfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.eqfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.eqfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if e:GetHandler():IsRelateToEffect(e) and tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then
		Duel.Equip(tp,e:GetHandler(),tc)
	end
end

function s.bdcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and e:GetHandler():GetEquipTarget()~=nil
end
function s.bdop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if not (ec and ec:IsFaceup()) then return end
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(-700)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	ec:RegisterEffect(e1)
	-- Generic rewrite (JP 79600 L135-154): pass counters=1 when ATK drops to <=0 so the event branches to the 500-intensity pull-out climax.
	Era.Trigger(c,"beads",ec,ec:GetAttack()<=0 and 1 or 0,c)
	if ec:GetAttack()<=0 then
		local dam=math.max(0,ec:GetBaseAttack())
		local ctrl=ec:GetControler()
		if Duel.Destroy(ec,REASON_EFFECT)>0 and dam>0 then
			Duel.Damage(ctrl,dam,REASON_EFFECT)
		end
	end
end
