--99610 マジック・オナホール / 魔法の肉穴 (Magic Onahole)
local s,id=GetID()
function s.initial_effect(c)
	--① When an opponent's monster declares an attack: target it -> negate attack & inflict damage equal to its ATK (optionally banish 99611 from GY to double damage)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DAMAGE+CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_ATTACK_ANNOUNCE)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local a=Duel.GetAttacker()
	if chkc then return chkc==a end
	if chk==0 then return a:IsOnField() and a:IsCanBeEffectTarget(e) end
	Duel.SetTargetCard(a)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,math.max(0,a:GetAttack()))
end
function s.bhfilter(c)
	return c:IsCode(99611) and c:IsAbleToRemove()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e) and tc:IsFaceup()) then return end
	local dam=math.max(0,tc:GetAttack())
	local doubled=false
	local bg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.bhfilter),tp,LOCATION_GRAVE,0,nil)
	if #bg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local rg=bg:Select(tp,1,1,nil)
		if Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)>0 then
			dam=dam*2
			doubled=true
		end
	end
	if Duel.NegateAttack() and dam>0 then
		Duel.Damage(1-tp,dam,REASON_EFFECT)
	end
	Era.Trigger(c,"onahole",tc,doubled and 2 or 1,c)
end
