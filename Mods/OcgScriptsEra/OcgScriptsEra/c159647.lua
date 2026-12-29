--AliVe♡Twins Ki-sikil & Lil-la Token (eraOCG2 159647)
local s,id=c159647,159647
function s.initial_effect(c)
	--① Can attack directly
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_DIRECT_ATTACK)
	c:RegisterEffect(e1)
	--Direct attack sex event (JP 159647 L387-397 攻撃後強制誘発: phantom full-body caress on opponent duelist)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e1b:SetCode(EVENT_BATTLED)
	e1b:SetCondition(s.evcon)
	e1b:SetOperation(s.evop)
	c:RegisterEffect(e1b)
	--② Destroyed at the end of the Battle Phase
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(s.bdtg)
	e2:SetOperation(s.bdop)
	c:RegisterEffect(e2)
	--③ If destroyed: mill 5, then add 1 "AliVe♡Twin" or "Live♥Do" Spell/Trap from GY to hand
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_DECKDES+CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_DESTROYED)
	e3:SetTarget(s.milltg)
	e3:SetOperation(s.millop)
	c:RegisterEffect(e3)
end
function s.evcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker()==e:GetHandler() and Duel.GetAttackTarget()==nil
end
function s.evop(e,tp,eg,ep,ev,re,r,rp)
	Era.NotifyCards(tp,e:GetHandler(),nil,59647)
	Stage.Notify("duel:59647:phantom",tp,59647,400,0)
end
function s.bdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,e:GetHandler(),1,0,0)
end
function s.bdop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.Destroy(c,REASON_EFFECT)
	end
end
function s.thfilter(c)
	return (c:IsSetCard(SET_ALIVE) or c:IsSetCard(SET_LIVEDO)) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.milltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDiscardDeck(tp,5) end
	Duel.SetOperationInfo(0,CATEGORY_DECKDES,nil,0,tp,5)
end
function s.millop(e,tp,eg,ep,ev,re,r,rp)
	Era.NotifyCards(tp,e:GetHandler(),nil,59647)
	Stage.Notify("duel:59647:destroy_open",tp,59647,0,0)
	if Duel.DiscardDeck(tp,5,REASON_EFFECT)>0 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,0,nil)
		if #g>0 then
			Duel.BreakEffect()
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=g:Select(tp,1,1,nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,sg)
		end
	end
	Era.NotifyCards(tp,e:GetHandler(),nil,59647)
	Stage.Notify("duel:59647:destroy_close",tp,59647,0,0)
end
