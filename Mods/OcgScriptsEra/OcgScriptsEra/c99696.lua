--Live♥Do Death★Troy (eraOCG2 99696)
local s,id=c99696,99696
function s.initial_effect(c)
	--① On taking battle damage from opponent's direct attack: destroy attacker, burn & heal = its ATK
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_DAMAGE+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_BATTLE_DAMAGE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.con)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
	--② In GY, opp declares direct attack -> opp loses 200 LP, you gain 200 LP
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCondition(s.feecon)
	e2:SetOperation(s.feeop)
	c:RegisterEffect(e2)
end
function s.con(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	return ep==tp and a and a:IsControler(1-tp) and Duel.GetAttackTarget()==nil
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	local a=Duel.GetAttacker()
	if chk==0 then return a and a:IsRelateToBattle() end
	local atk=math.max(0,a:GetAttack())
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,a,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,atk)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,atk)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	if a and a:IsRelateToBattle() then
		local atk=math.max(0,a:GetAttack())
		if Duel.Destroy(a,REASON_EFFECT)>0 then
			if atk>0 then
				Duel.Damage(1-tp,atk,REASON_EFFECT)
				Duel.Recover(tp,atk,REASON_EFFECT)
			end
			Era.Trigger(e:GetHandler(),"trojan",a,0)
		end
	end
end
function s.feecon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp) and Duel.GetAttackTarget()==nil
end
function s.feeop(e,tp,eg,ep,ev,re,r,rp)
	Stage.Notify("duel:79695:fee",tp,79695,0,0)
	Duel.SetLP(1-tp,math.max(0,Duel.GetLP(1-tp)-200))
	Duel.Recover(tp,200,REASON_EFFECT)
end
